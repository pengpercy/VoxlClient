using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace VoxlClient.Services;

public sealed class UpdateService
{
    private const string GitHubReleasesApiUrl = "https://api.github.com/repos/pengpercy/VoxlClient/releases";

    private static HttpClient CreateClient(TimeSpan timeout)
    {
        var handler = new HttpClientHandler
        {
            UseProxy = true,
            AutomaticDecompression = System.Net.DecompressionMethods.GZip | System.Net.DecompressionMethods.Deflate
        };
        var client = new HttpClient(handler) { Timeout = timeout };
        client.DefaultRequestHeaders.Add("User-Agent", "VoxlClient");

        return client;
    }

    public async Task<ReleaseInfo?> CheckForUpdatesAsync(string currentVersion, CancellationToken cancellationToken = default)
    {
        var release = await GetLatestReleaseAsync(cancellationToken);
        if (release is null)
            return null;

        var serverVersion = release.TagName.TrimStart('v');
        if (Version.TryParse(serverVersion, out var sVer) &&
            Version.TryParse(currentVersion.TrimStart('v'), out var cVer) &&
            sVer > cVer)
        {
            return release;
        }

        return null;
    }

    public async Task<ReleaseInfo?> GetLatestReleaseAsync(CancellationToken cancellationToken = default)
    {
        using var client = CreateClient(TimeSpan.FromSeconds(15));
        client.DefaultRequestHeaders.Add("Accept", "application/vnd.github+json");
        using var response = await client.GetAsync(GitHubReleasesApiUrl, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new HttpRequestException($"HTTP {(int)response.StatusCode} {response.ReasonPhrase}: {body}");
        }

        var json = await response.Content.ReadAsStringAsync(cancellationToken);
        var releases = JsonSerializer.Deserialize(json, GitHubJsonContext.Default.ListReleaseInfo) ?? [];

        return releases
            .Where(r => !r.Draft && !r.Prerelease && Version.TryParse(r.TagName.TrimStart('v'), out _))
            .OrderByDescending(r => Version.Parse(r.TagName.TrimStart('v')))
            .FirstOrDefault();
    }

    /// <summary>
    /// Streams the asset to <paramref name="destinationPath"/>, reporting (bytes received, total bytes or -1),
    /// and verifies against GitHub's SHA-256 digest when present.
    /// </summary>
    public async Task DownloadUpdateAsync(
        ReleaseAsset asset,
        string destinationPath,
        IProgress<(long Received, long Total)> progress,
        CancellationToken cancellationToken, string? mirror = null)
    {
        using var client = CreateClient(TimeSpan.FromMinutes(10));
        await DownloadAsync(client, asset, destinationPath, progress, cancellationToken, mirror);
    }

    private static async Task<bool> IsMainlandChinaAsync(HttpClient client, CancellationToken token)
    {
        using var probe = CancellationTokenSource.CreateLinkedTokenSource(token);
        probe.CancelAfter(TimeSpan.FromSeconds(2));
        try
        {
            var country = await client.GetStringAsync("https://ipinfo.io/country", probe.Token);
            return country.Trim().Equals("CN", StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or OperationCanceledException)
        {
            token.ThrowIfCancellationRequested();
            return false;
        }
    }

    internal static string? NormalizeMirror(string? address)
    {
        var value = address?.Trim();
        if (string.IsNullOrEmpty(value)) return "";
        if (value.Length > 1024 || value.Any(char.IsWhiteSpace) || value.Contains('\\') ||
            !Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps ||
            !uri.IsWellFormedOriginalString() || uri.UserInfo.Length != 0 ||
            uri.Query.Length != 0 || uri.Fragment.Length != 0) return null;
        return uri.AbsoluteUri.TrimEnd('/') + "/";
    }

    internal static async Task DownloadAsync(HttpClient client, ReleaseAsset asset, string destinationPath,
        IProgress<(long Received, long Total)> progress, CancellationToken token, string? mirror = null)
    {
        var url = asset.BrowserDownloadUrl;
        // Only proxy public release assets with a digest supplied by GitHub itself.
        if (url.StartsWith("https://github.com/pengpercy/VoxlClient/releases/download/", StringComparison.OrdinalIgnoreCase)
            && asset.Digest is { Length: 71 } digest && digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)
            && digest[7..].All(Uri.IsHexDigit))
        {
            var custom = NormalizeMirror(mirror);
            string[] prefixes = !string.IsNullOrEmpty(custom) ? [custom]
                : await IsMainlandChinaAsync(client, token)
                    ? ["https://githubproxy.cc/", "https://gh-proxy.com/", "https://ghfast.top/"]
                    : [];
            foreach (var prefix in prefixes)
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    await DownloadFromAsync(client, prefix + url, asset, destinationPath, progress, true, token);
                    return;
                }
                catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidDataException or OperationCanceledException)
                {
                    token.ThrowIfCancellationRequested();
                    progress.Report((0, asset.Size));
                }
            }
        }

        await DownloadFromAsync(client, url, asset, destinationPath, progress, false, token);
    }

    private static async Task DownloadFromAsync(HttpClient client, string url, ReleaseAsset asset, string destinationPath,
        IProgress<(long Received, long Total)> progress, bool mirror, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromMinutes(mirror ? 2 : 10));
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(deadline.Token);
        timeout.CancelAfter(mirror ? TimeSpan.FromSeconds(6) : TimeSpan.FromMinutes(10));
        using var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
        response.EnsureSuccessStatusCode();
        var length = response.Content.Headers.ContentLength;
        if (asset.Size > 0 && length.HasValue && length != asset.Size)
            throw new InvalidDataException($"Unexpected size for {asset.Name}.");

        var total = asset.Size > 0 ? asset.Size : length ?? -1L;
        var partial = destinationPath + "." + Guid.NewGuid().ToString("N") + ".part";
        try
        {
            using var sha256 = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
            long received = 0;
            await using (var file = new FileStream(partial, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                var buffer = new byte[81920];
                while (true)
                {
                    // ResponseHeadersRead needs a separate timeout for stalled bodies.
                    timeout.CancelAfter(TimeSpan.FromSeconds(mirror ? 10 : 60));
                    var count = await stream.ReadAsync(buffer, timeout.Token);
                    if (count == 0) break;
                    received += count;
                    if (total > 0 && received > total)
                        throw new InvalidDataException($"Unexpected size for {asset.Name}.");
                    await file.WriteAsync(buffer.AsMemory(0, count), token);
                    sha256.AppendData(buffer, 0, count);
                    progress.Report((received, total));
                }
            }

            if (total > 0 && received != total)
                throw new InvalidDataException($"Incomplete download for {asset.Name}.");
            if (asset.Digest?.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase) == true &&
                !Convert.ToHexString(sha256.GetHashAndReset()).Equals(asset.Digest[7..], StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"Checksum mismatch for {asset.Name}.");

            token.ThrowIfCancellationRequested();
            File.Move(partial, destinationPath, overwrite: true);
        }
        catch (OperationCanceledException ex) when (!token.IsCancellationRequested)
        {
            throw new HttpRequestException($"Download timed out for {asset.Name}.", ex);
        }
        finally
        {
            File.Delete(partial);
        }
    }
}

public sealed class ReleaseInfo
{
    [JsonPropertyName("tag_name")]
    public string TagName { get; set; } = "";

    [JsonPropertyName("html_url")]
    public string HtmlUrl { get; set; } = "";

    [JsonPropertyName("body")]
    public string Body { get; set; } = "";

    [JsonPropertyName("draft")]
    public bool Draft { get; set; }

    [JsonPropertyName("prerelease")]
    public bool Prerelease { get; set; }

    [JsonPropertyName("assets")]
    public List<ReleaseAsset> Assets { get; set; } = [];
}

public sealed class ReleaseAsset
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    [JsonPropertyName("browser_download_url")]
    public string BrowserDownloadUrl { get; set; } = "";

    [JsonPropertyName("size")]
    public long Size { get; set; }

    [JsonPropertyName("digest")]
    public string? Digest { get; set; }
}

[JsonSourceGenerationOptions(WriteIndented = false, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(ReleaseInfo))]
[JsonSerializable(typeof(List<ReleaseInfo>))]
public partial class GitHubJsonContext : JsonSerializerContext
{
}
