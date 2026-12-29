using System.Collections.Concurrent;
using System.Globalization;
using Microsoft.Extensions.FileProviders;

namespace WebBuildServer;

/// <summary>
/// Header helpers for serving Unity WebGL static builds with the right
/// Content-Encoding and Content-Type headers.
/// </summary>
internal static class WebBuildStaticFiles
{
    private static readonly ConcurrentDictionary<string, bool> GzipSniffCache = new(StringComparer.Ordinal);

    /// <summary>Sets Content-Encoding unless a response header is already present.</summary>
    public static void SetContentEncoding(HttpResponse response, string encoding)
    {
        if (!response.Headers.ContainsKey("Content-Encoding"))
        {
            response.Headers["Content-Encoding"] = encoding;
        }
    }

    /// <summary>
    /// Unity WebGL names compressed build files &lt;hash&gt;.wasm.unityweb,
    /// &lt;hash&gt;.framework.js.unityweb, &lt;hash&gt;.data.unityweb, and &lt;hash&gt;.symbols.json.unityweb.
    /// The outer .unityweb extension hides the real type, so map it from the inner extension.
    /// </summary>
    public static string UnityWebContentType(string name)
    {
        if (name.EndsWith(".wasm.unityweb", StringComparison.OrdinalIgnoreCase))
        {
            return "application/wasm";
        }
        if (name.EndsWith(".js.unityweb", StringComparison.OrdinalIgnoreCase))
        {
            return "application/javascript";
        }
        if (name.EndsWith(".json.unityweb", StringComparison.OrdinalIgnoreCase))
        {
            return "application/json";
        }
        return "application/octet-stream";
    }

    /// <summary>
    /// Gzip streams start with 0x1F 0x8B. Sniffing the content, rather than trusting
    /// the .unityweb extension, keeps an uncompressed or Brotli file from being labeled gzip.
    /// Results are cached per file path, length, and last-modified time.
    /// </summary>
    public static bool IsGzipFile(IFileInfo file)
    {
        string key = (file.PhysicalPath ?? file.Name) + "|" + file.Length.ToString(CultureInfo.InvariantCulture)
            + "|" + file.LastModified.UtcTicks.ToString(CultureInfo.InvariantCulture);
        if (GzipSniffCache.TryGetValue(key, out bool cached))
        {
            return cached;
        }

        bool isGzip;
        try
        {
            using var stream = file.CreateReadStream();
            Span<byte> magic = stackalloc byte[2];
            int read = stream.ReadAtLeast(magic, magic.Length, throwOnEndOfStream: false);
            isGzip = read == 2 && magic[0] == 0x1F && magic[1] == 0x8B;
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }

        GzipSniffCache[key] = isGzip;
        return isGzip;
    }
}
