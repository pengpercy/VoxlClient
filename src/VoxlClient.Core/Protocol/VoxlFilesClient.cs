using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace VoxlClient.Core.Protocol;

public sealed class VoxlFileEntry
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    [JsonPropertyName("dir")]
    public bool IsDir { get; set; }

    [JsonPropertyName("size")]
    public long Size { get; set; }

    [JsonPropertyName("mtime")]
    public long ModifiedUnixMs { get; set; }

    [JsonIgnore]
    public string DisplaySize => IsDir ? "—" : FormatBytes(Size);

    private static string FormatBytes(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} B",
        < 1024 * 1024 => $"{bytes / 1024.0:F1} KB",
        < 1024L * 1024 * 1024 => $"{bytes / 1024.0 / 1024.0:F1} MB",
        _ => $"{bytes / 1024.0 / 1024.0 / 1024.0:F2} GB"
    };
}

public sealed class VoxlFileListResponse
{
    [JsonPropertyName("path")]
    public string Path { get; set; } = "";

    [JsonPropertyName("entries")]
    public List<VoxlFileEntry> Entries { get; set; } = [];
}

public sealed class VoxlUploadResponse
{
    [JsonPropertyName("path")]
    public string Path { get; set; } = "";

    [JsonPropertyName("size")]
    public long Size { get; set; }

    [JsonPropertyName("dropReceipt")]
    public string? DropReceipt { get; set; }
}

public sealed class VoxlDropStartRequest
{
    [JsonPropertyName("x")]
    public int X { get; set; }

    [JsonPropertyName("y")]
    public int Y { get; set; }
}

public sealed class VoxlDropStartResponse
{
    [JsonPropertyName("batch")]
    public string Batch { get; set; } = "";
}

public sealed class VoxlDropFinishRequest
{
    [JsonPropertyName("batch")]
    public string Batch { get; set; } = "";

    [JsonPropertyName("receipts")]
    public List<string> Receipts { get; set; } = [];
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(VoxlFileListResponse))]
[JsonSerializable(typeof(VoxlUploadResponse))]
[JsonSerializable(typeof(VoxlDropStartRequest))]
[JsonSerializable(typeof(VoxlDropStartResponse))]
[JsonSerializable(typeof(VoxlDropFinishRequest))]
internal partial class VoxlFilesJsonContext : JsonSerializerContext
{
}

/// <summary>
/// HTTP client for tembo/voxl's built-in file transfer routes:
/// GET /files/list, GET /files/download, PUT /files/upload, POST /files/drop/start, POST /files/drop.
/// Uses dedicated connections so transfers never block the WebSocket video stream.
/// </summary>
public sealed class VoxlFilesClient : IDisposable
{
    private const string UploadHeader = "x-voxl-upload";
    private const string DropBatchHeader = "x-voxl-drop-batch";

    private readonly HttpClient _http;
    private readonly string _baseOrigin;
    private readonly string? _token;

    public VoxlFilesClient(ResolvedVoxlEndpoint endpoint, bool ignoreTlsErrors)
    {
        var wsUri = endpoint.WebSocketUri;
        var scheme = wsUri.Scheme.Equals("wss", StringComparison.OrdinalIgnoreCase) ? "https" : "http";
        _baseOrigin = wsUri.IsDefaultPort
            ? $"{scheme}://{wsUri.Host}"
            : $"{scheme}://{wsUri.Host}:{wsUri.Port}";

        _token = ExtractQueryParam(wsUri.Query, "token");

        var handler = new SocketsHttpHandler
        {
            UseProxy = false,
            PooledConnectionLifetime = TimeSpan.FromMinutes(2)
        };
        if (ignoreTlsErrors)
        {
            handler.SslOptions.RemoteCertificateValidationCallback = static (_, _, _, _) => true;
        }

        _http = new HttpClient(handler) { Timeout = TimeSpan.FromMinutes(30) };
        if (!string.IsNullOrEmpty(endpoint.AuthorizationHeaderValue) &&
            AuthenticationHeaderValue.TryParse(endpoint.AuthorizationHeaderValue, out var authHeader))
        {
            _http.DefaultRequestHeaders.Authorization = authHeader;
        }
    }

    public async Task<VoxlFileListResponse> ListAsync(string relativePath = "", CancellationToken ct = default)
    {
        var url = BuildUrl("/files/list", ("path", relativePath));
        using var response = await _http.GetAsync(url, ct);
        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        var result = await JsonSerializer.DeserializeAsync(stream, VoxlFilesJsonContext.Default.VoxlFileListResponse, ct);
        return result ?? new VoxlFileListResponse { Path = relativePath };
    }

    public async Task<VoxlUploadResponse> UploadFileAsync(
        string localPath,
        string remoteDir,
        string subPath = "",
        string? dropBatchId = null,
        IProgress<(long Sent, long Total)>? progress = null,
        CancellationToken ct = default)
    {
        var fileName = Path.GetFileName(localPath);
        var query = new List<(string Key, string Value)>
        {
            ("path", remoteDir),
            ("name", fileName)
        };
        if (!string.IsNullOrEmpty(subPath))
            query.Add(("sub", subPath));

        var url = BuildUrl("/files/upload", query.ToArray());
        await using var fileStream = new FileStream(localPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        var total = fileStream.Length;

        using var request = new HttpRequestMessage(HttpMethod.Put, url)
        {
            Content = new ProgressStreamContent(fileStream, total, progress, ct)
        };
        request.Headers.Add(UploadHeader, "1");
        if (!string.IsNullOrEmpty(dropBatchId))
            request.Headers.Add(DropBatchHeader, dropBatchId);

        using var response = await _http.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
        {
            var errBody = await response.Content.ReadAsStringAsync(ct);
            throw new HttpRequestException($"Upload failed (HTTP {(int)response.StatusCode}): {errBody}");
        }

        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        return await JsonSerializer.DeserializeAsync(stream, VoxlFilesJsonContext.Default.VoxlUploadResponse, ct)
               ?? new VoxlUploadResponse { Path = $"{remoteDir}/{fileName}".TrimStart('/'), Size = total };
    }

    public async Task DownloadAsync(
        string remotePath,
        string localDestinationPath,
        IProgress<(long Received, long Total)>? progress = null,
        CancellationToken ct = default)
    {
        var url = BuildUrl("/files/download", ("path", remotePath));
        using var response = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();

        var total = response.Content.Headers.ContentLength ?? -1L;
        await using var src = await response.Content.ReadAsStreamAsync(ct);
        await using var dst = new FileStream(localDestinationPath, FileMode.Create, FileAccess.Write, FileShare.None);
        var buffer = new byte[81920];
        long received = 0;
        int read;
        while ((read = await src.ReadAsync(buffer, ct)) > 0)
        {
            await dst.WriteAsync(buffer.AsMemory(0, read), ct);
            received += read;
            progress?.Report((received, total));
        }
    }

    public async Task<string?> TryDropStartAsync(int desktopX, int desktopY, CancellationToken ct = default)
    {
        try
        {
            var url = BuildUrl("/files/drop/start");
            var payload = JsonSerializer.Serialize(
                new VoxlDropStartRequest { X = desktopX, Y = desktopY },
                VoxlFilesJsonContext.Default.VoxlDropStartRequest);

            using var request = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = new StringContent(payload, Encoding.UTF8, "application/json")
            };
            request.Headers.Add(UploadHeader, "1");

            using var response = await _http.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
                return null;

            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            var res = await JsonSerializer.DeserializeAsync(stream, VoxlFilesJsonContext.Default.VoxlDropStartResponse, ct);
            return string.IsNullOrEmpty(res?.Batch) ? null : res.Batch;
        }
        catch
        {
            return null;
        }
    }

    public async Task TryDropFinishAsync(string batchId, IReadOnlyList<string> receipts, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(batchId) || receipts.Count == 0)
            return;
        try
        {
            var url = BuildUrl("/files/drop");
            var payload = JsonSerializer.Serialize(
                new VoxlDropFinishRequest { Batch = batchId, Receipts = [.. receipts] },
                VoxlFilesJsonContext.Default.VoxlDropFinishRequest);

            using var request = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = new StringContent(payload, Encoding.UTF8, "application/json")
            };
            request.Headers.Add(UploadHeader, "1");

            using var _ = await _http.SendAsync(request, ct);
        }
        catch
        {
        }
    }

    private string BuildUrl(string route, params (string Key, string Value)[] queryParams)
    {
        var sb = new StringBuilder();
        sb.Append(_baseOrigin).Append(route);
        var hasQuery = false;

        foreach (var (key, value) in queryParams)
        {
            sb.Append(hasQuery ? '&' : '?');
            sb.Append(Uri.EscapeDataString(key)).Append('=').Append(Uri.EscapeDataString(value));
            hasQuery = true;
        }

        if (!string.IsNullOrEmpty(_token))
        {
            sb.Append(hasQuery ? '&' : '?');
            sb.Append("token=").Append(Uri.EscapeDataString(_token));
        }

        return sb.ToString();
    }

    private static string? ExtractQueryParam(string query, string name)
    {
        if (string.IsNullOrEmpty(query))
            return null;
        var span = query.AsSpan();
        if (span.Length > 0 && span[0] == '?')
            span = span[1..];

        while (!span.IsEmpty)
        {
            var amp = span.IndexOf('&');
            var pair = amp >= 0 ? span[..amp] : span;
            span = amp >= 0 ? span[(amp + 1)..] : [];

            var eq = pair.IndexOf('=');
            if (eq > 0 && pair[..eq].Equals(name.AsSpan(), StringComparison.Ordinal))
                return Uri.UnescapeDataString(pair[(eq + 1)..].ToString());
        }
        return null;
    }

    public void Dispose() => _http.Dispose();

    private sealed class ProgressStreamContent(
        Stream stream,
        long totalLength,
        IProgress<(long Sent, long Total)>? progress,
        CancellationToken ct) : HttpContent
    {
        private const int BufferSize = 81920;

        protected override async Task SerializeToStreamAsync(Stream target, System.Net.TransportContext? context)
        {
            var buffer = new byte[BufferSize];
            long sent = 0;
            int read;
            while ((read = await stream.ReadAsync(buffer, ct)) > 0)
            {
                await target.WriteAsync(buffer.AsMemory(0, read), ct);
                sent += read;
                progress?.Report((sent, totalLength));
            }
        }

        protected override bool TryComputeLength(out long length)
        {
            length = totalLength;
            return true;
        }
    }
}
