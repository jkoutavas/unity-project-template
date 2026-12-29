using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Xunit;

namespace WebBuildServer.Tests;

// Content-Type and Content-Encoding headers from WebBuildServer,
// exercised against the real server process.
public sealed class WebBuildStaticFileTests : IDisposable
{
    private readonly string webRoot;
    private readonly Process process;
    private readonly int port;

    public WebBuildStaticFileTests()
    {
        webRoot = Path.Combine(Path.GetTempPath(), "webbuild-server-test-" + Guid.NewGuid().ToString("N"));
        string build = Path.Combine(webRoot, "Build");
        Directory.CreateDirectory(build);
        File.WriteAllText(Path.Combine(webRoot, "index.html"), "<!doctype html><title>test</title>");

        WriteGzip(Path.Combine(build, "aaaa.wasm.unityweb"), new byte[] { 0x00, 0x61, 0x73, 0x6D, 0x01, 0x00, 0x00, 0x00 });
        WriteGzip(Path.Combine(build, "bbbb.data.unityweb"), Encoding.UTF8.GetBytes("UnityWebData1.0 fake data"));
        WriteGzip(Path.Combine(build, "cccc.framework.js.unityweb"), Encoding.UTF8.GetBytes("var Module = {};"));
        WriteGzip(Path.Combine(build, "dddd.symbols.json.unityweb"), Encoding.UTF8.GetBytes("{}"));

        // Not gzip: plain text, and bytes without gzip magic.
        File.WriteAllText(Path.Combine(build, "eeee.wasm.unityweb"), "not compressed");
        File.WriteAllBytes(Path.Combine(build, "ffff.data.unityweb"), new byte[] { 0x5B, 0x00, 0x00, 0x04, 0x11, 0x22 });
        File.WriteAllBytes(Path.Combine(build, "gggg.framework.js.unityweb"), Array.Empty<byte>());

        WriteGzip(Path.Combine(build, "legacy.wasm.gz"), new byte[] { 0x00, 0x61, 0x73, 0x6D });
        File.WriteAllBytes(Path.Combine(build, "legacy.wasm.br"), new byte[] { 0x5B, 0x00, 0x00 });
        File.WriteAllText(Path.Combine(build, "hhhh.loader.js"), "function load() {}");

        port = FreePort();
        string dll = Path.Combine(AppContext.BaseDirectory, "WebBuildServer.dll");
        var psi = new ProcessStartInfo("dotnet", $"\"{dll}\" --port {port} --webbuild \"{webRoot}\"")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        process = Process.Start(psi) ?? throw new InvalidOperationException("server did not start");
        var deadline = DateTime.UtcNow.AddSeconds(30);
        using var http = new HttpClient();
        while (true)
        {
            try
            {
                var res = http.GetAsync($"http://127.0.0.1:{port}/health").GetAwaiter().GetResult();
                if (res.StatusCode == HttpStatusCode.OK)
                {
                    break;
                }
            }
            catch (HttpRequestException)
            {
            }
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException("server did not become healthy");
            }
            Thread.Sleep(150);
        }
    }

    public void Dispose()
    {
        try
        {
            process.Kill(entireProcessTree: true);
            process.WaitForExit(5000);
        }
        catch (InvalidOperationException)
        {
        }
        process.Dispose();
        try
        {
            Directory.Delete(webRoot, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    [Theory]
    [InlineData("aaaa.wasm.unityweb", "application/wasm")]
    [InlineData("bbbb.data.unityweb", "application/octet-stream")]
    [InlineData("cccc.framework.js.unityweb", "application/javascript")]
    [InlineData("dddd.symbols.json.unityweb", "application/json")]
    public async Task GzipUnityWeb_GetsGzipEncodingAndInnerContentType(string file, string contentType)
    {
        using var res = await GetAsync("/Build/" + file);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Equal("gzip", ContentEncodingOf(res));
        Assert.Equal(contentType, res.Content.Headers.ContentType?.MediaType);

        byte[] body = await res.Content.ReadAsByteArrayAsync();
        Assert.True(body.Length >= 2 && body[0] == 0x1F && body[1] == 0x8B);
    }

    [Theory]
    [InlineData("eeee.wasm.unityweb", "application/wasm")]
    [InlineData("ffff.data.unityweb", "application/octet-stream")]
    [InlineData("gggg.framework.js.unityweb", "application/javascript")]
    public async Task NonGzipUnityWeb_IsNotLabeledGzip(string file, string contentType)
    {
        using var res = await GetAsync("/Build/" + file);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Null(ContentEncodingOf(res));
        Assert.Equal(contentType, res.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task GzipAndBrotliExtensions_KeepTheirEncoding()
    {
        using var gz = await GetAsync("/Build/legacy.wasm.gz");
        Assert.Equal(HttpStatusCode.OK, gz.StatusCode);
        Assert.Equal("gzip", ContentEncodingOf(gz));

        using var br = await GetAsync("/Build/legacy.wasm.br");
        Assert.Equal(HttpStatusCode.OK, br.StatusCode);
        Assert.Equal("br", ContentEncodingOf(br));
    }

    [Fact]
    public async Task PlainFiles_HaveNoContentEncoding()
    {
        using var loader = await GetAsync("/Build/hhhh.loader.js");
        Assert.Equal(HttpStatusCode.OK, loader.StatusCode);
        Assert.Null(ContentEncodingOf(loader));
        Assert.Equal("text/javascript", loader.Content.Headers.ContentType?.MediaType);

        using var index = await GetAsync("/");
        Assert.Equal(HttpStatusCode.OK, index.StatusCode);
        Assert.Null(ContentEncodingOf(index));
    }

    [Fact]
    public async Task GzipUnityWeb_HeadRequest_GetsGzipEncoding()
    {
        using var http = Client();
        using var req = new HttpRequestMessage(HttpMethod.Head, "/Build/aaaa.wasm.unityweb");
        using var res = await http.SendAsync(req);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Equal("gzip", ContentEncodingOf(res));
        Assert.Equal("application/wasm", res.Content.Headers.ContentType?.MediaType);
    }

    private async Task<HttpResponseMessage> GetAsync(string path)
    {
        using var http = Client();
        return await http.GetAsync(path);
    }

    private HttpClient Client()
    {
        var handler = new HttpClientHandler { AutomaticDecompression = DecompressionMethods.None };
        return new HttpClient(handler) { BaseAddress = new Uri($"http://127.0.0.1:{port}") };
    }

    private static string? ContentEncodingOf(HttpResponseMessage res)
    {
        if (res.Content.Headers.ContentEncoding.Count > 0)
        {
            return string.Join(", ", res.Content.Headers.ContentEncoding);
        }
        return res.Headers.TryGetValues("Content-Encoding", out var values) ? string.Join(", ", values) : null;
    }

    private static void WriteGzip(string path, byte[] content)
    {
        using var file = File.Create(path);
        using var gzip = new GZipStream(file, CompressionLevel.Optimal);
        gzip.Write(content);
    }

    private static int FreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int free = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return free;
    }
}
