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
        client.DefaultRequestHeaders.Add("Accept", "application/vnd.github+json");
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
        CancellationToken cancellationToken)
    {
        using var client = CreateClient(TimeSpan.FromMinutes(10));
        using var response = await client.GetAsync(asset.BrowserDownloadUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();

        var totalBytes = response.Content.Headers.ContentLength ?? (asset.Size > 0 ? asset.Size : -1L);

        using var sha256 = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        await using (var stream = await response.Content.ReadAsStreamAsync(cancellationToken))
        await using (var fileStream = new FileStream(destinationPath, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            var buffer = new byte[81920];
            long totalRead = 0;
            int bytesRead;
            while ((bytesRead = await stream.ReadAsync(buffer, cancellationToken)) > 0)
            {
                await fileStream.WriteAsync(buffer.AsMemory(0, bytesRead), cancellationToken);
                sha256.AppendData(buffer, 0, bytesRead);
                totalRead += bytesRead;
                progress.Report((totalRead, totalBytes));
            }
        }

        const string digestPrefix = "sha256:";
        if (asset.Digest?.StartsWith(digestPrefix, StringComparison.OrdinalIgnoreCase) == true)
        {
            var actual = Convert.ToHexStringLower(sha256.GetHashAndReset());
            if (!actual.Equals(asset.Digest[digestPrefix.Length..], StringComparison.OrdinalIgnoreCase))
            {
                File.Delete(destinationPath);
                throw new InvalidDataException($"Checksum mismatch for {asset.Name}.");
            }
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
