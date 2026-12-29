using System.Globalization;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.FileProviders;
using WebBuildServer;

int port = 8080;
string? webBuildPath = null;

for (int i = 0; i < args.Length; i++)
{
    if (args[i] == "--port" && i + 1 < args.Length
        && int.TryParse(args[i + 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedPort)
        && parsedPort > 0 && parsedPort <= 65535)
    {
        port = parsedPort;
        i++;
    }
    else if (args[i] == "--webbuild" && i + 1 < args.Length)
    {
        webBuildPath = args[i + 1];
        i++;
    }
}

string rawPath = webBuildPath ?? Path.Combine("Project", "WebBuild");
string candidate = Path.GetFullPath(rawPath);
if (!Directory.Exists(candidate) && !Path.IsPathRooted(rawPath))
{
    string parentCandidate = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "..", rawPath));
    if (Directory.Exists(parentCandidate))
    {
        candidate = parentCandidate;
    }
}
webBuildPath = candidate;
if (!Directory.Exists(webBuildPath))
{
    Console.Error.WriteLine("WebGL build directory not found: " + webBuildPath);
    Console.Error.WriteLine("Usage: dotnet run --project WebBuildServer -- --port 8080 --webbuild Project/WebBuild");
    return 1;
}

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseUrls($"http://127.0.0.1:{port}");
builder.Logging.SetMinimumLevel(LogLevel.Warning);

var app = builder.Build();

app.MapGet("/health", () => Results.Ok("ok"));

var provider = new FileExtensionContentTypeProvider();
provider.Mappings[".wasm"] = "application/wasm";
provider.Mappings[".data"] = "application/octet-stream";
provider.Mappings[".unityweb"] = "application/octet-stream";
provider.Mappings[".symbols.json"] = "application/json";
provider.Mappings[".gz"] = "application/octet-stream";
provider.Mappings[".br"] = "application/octet-stream";

var fileProvider = new PhysicalFileProvider(webBuildPath);
app.UseDefaultFiles(new DefaultFilesOptions
{
    FileProvider = fileProvider,
});
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = fileProvider,
    ContentTypeProvider = provider,
    ServeUnknownFileTypes = true,
    DefaultContentType = "application/octet-stream",
    OnPrepareResponse = ctx =>
    {
        var response = ctx.Context.Response;
        response.Headers["Cache-Control"] = "no-cache, no-store, must-revalidate";
        var name = ctx.File.Name;
        if (name.EndsWith(".br", StringComparison.OrdinalIgnoreCase))
        {
            WebBuildStaticFiles.SetContentEncoding(response, "br");
        }
        else if (name.EndsWith(".gz", StringComparison.OrdinalIgnoreCase))
        {
            WebBuildStaticFiles.SetContentEncoding(response, "gzip");
        }
        else if (name.EndsWith(".unityweb", StringComparison.OrdinalIgnoreCase))
        {
            response.ContentType = WebBuildStaticFiles.UnityWebContentType(name);
            if (WebBuildStaticFiles.IsGzipFile(ctx.File))
            {
                WebBuildStaticFiles.SetContentEncoding(response, "gzip");
            }
        }
    },
});

Console.WriteLine($"WebBuildServer listening on http://127.0.0.1:{port}");
Console.WriteLine($"  Serving: {webBuildPath}");
Console.WriteLine($"  Health:  http://127.0.0.1:{port}/health");

await app.RunAsync();
return 0;
