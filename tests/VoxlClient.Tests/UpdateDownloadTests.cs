using System.Net;
using System.Security.Cryptography;
using VoxlClient.Services;

namespace VoxlClient.Tests;

public sealed class UpdateDownloadTests : IDisposable
{
    private const string Official = "https://github.com/pengpercy/VoxlClient/releases/download/v1/test.zip";
    private const string First = "https://githubproxy.cc/" + Official;
    private const string Second = "https://gh-proxy.com/" + Official;
    private const string Third = "https://ghfast.top/" + Official;
    private const string Country = "https://ipinfo.io/country";
    private readonly DirectoryInfo _dir = Directory.CreateTempSubdirectory();
    private readonly ReleaseAsset _asset = new()
    {
        Name = "test.zip", BrowserDownloadUrl = Official, Size = 4,
        Digest = "sha256:" + Convert.ToHexString(SHA256.HashData("good"u8))
    };

    public void Dispose() => _dir.Delete(true);

    private sealed class Handler(Func<string, string> serve) : HttpMessageHandler
    {
        public List<string> Requests { get; } = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var url = request.RequestUri!.AbsoluteUri;
            Requests.Add(url);
            var body = serve(url);
            return Task.FromResult(new HttpResponseMessage(body == "503" ? HttpStatusCode.ServiceUnavailable : HttpStatusCode.OK)
                { Content = new StringContent(body) });
        }
    }

    private async Task Download(Handler handler, CancellationToken token = default, string? mirror = null)
    {
        using var client = new HttpClient(handler);
        var path = Path.Combine(_dir.FullName, _asset.Name);
        await UpdateService.DownloadAsync(client, _asset, path, new Progress<(long, long)>(), token, mirror);
        Assert.Equal("good", await File.ReadAllTextAsync(path, token));
        Assert.Single(_dir.GetFiles());
    }

    [Theory]
    [InlineData("CN\n", First)]
    [InlineData("US", Official)]
    [InlineData("HK", Official)]
    [InlineData("503", Official)]
    public async Task RoutesByEgressCountry(string country, string expected)
    {
        var handler = new Handler(url => url == Country ? country : "good");
        await Download(handler);
        Assert.Equal([Country, expected], handler.Requests);
    }

    [Fact]
    public async Task SkipsMirrorsWithoutOfficialDigest()
    {
        _asset.Digest = null;
        var handler = new Handler(_ => "good");
        await Download(handler);
        Assert.Equal([Official], handler.Requests);
    }

    [Fact]
    public async Task FallsBackAfterTimeoutAndCorruptMirror()
    {
        var handler = new Handler(url => url switch
        {
            Country => "CN", First => throw new TaskCanceledException(), Second => "fake", Third => "503", _ => "good"
        });
        await Download(handler);
        Assert.Equal([Country, First, Second, Third, Official], handler.Requests);
    }

    [Fact]
    public async Task StopsAfterSuccessfulBackup()
    {
        var handler = new Handler(url => url switch { Country => "CN", First => "503", _ => "good" });
        await Download(handler);
        Assert.Equal([Country, First, Second], handler.Requests);
    }

    [Fact]
    public async Task RejectsAllCorruptDownloads()
    {
        var handler = new Handler(url => url == Country ? "CN" : "fake");
        await Assert.ThrowsAsync<InvalidDataException>(() => Download(handler));
        Assert.Empty(_dir.GetFiles());
    }

    [Fact]
    public async Task CancellationPreventsFallback()
    {
        using var cts = new CancellationTokenSource();
        var handler = new Handler(url =>
        {
            if (url == Country) return "CN";
            cts.Cancel();
            throw new OperationCanceledException(cts.Token);
        });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Download(handler, cts.Token));
        Assert.Equal([Country, First], handler.Requests);
        Assert.Empty(_dir.GetFiles());
    }

    [Theory]
    [InlineData("  ", "")]
    [InlineData(" https://mirror.example/path ", "https://mirror.example/path/")]
    [InlineData("https://mirror.example///", "https://mirror.example/")]
    [InlineData("http://mirror.example", null)]
    [InlineData("https://user@mirror.example", null)]
    [InlineData("https://mirror.example/?token=x", null)]
    [InlineData("https://mirror.example/#fragment", null)]
    [InlineData("mirror.example", null)]
    public void ValidatesPrefix(string address, string? expected) =>
        Assert.Equal(expected, UpdateService.NormalizeMirror(address));

    [Fact]
    public async Task CustomMirrorBypassesCountryLookupAndFallsBackToOfficial()
    {
        const string custom = "https://mirror.example/path";
        var handler = new Handler(url => url == Official ? "good" : "fake");
        await Download(handler, mirror: custom);
        Assert.Equal([custom + "/" + Official, Official], handler.Requests);
    }

    [Fact]
    public async Task CustomMirrorRequiresOfficialDigest()
    {
        _asset.Digest = null;
        var handler = new Handler(_ => "good");
        await Download(handler, mirror: "https://mirror.example/");
        Assert.Equal([Official], handler.Requests);
    }

    [Fact]
    public async Task UsesCustomMirrorWithoutProbingOtherHosts()
    {
        var handler = new Handler(_ => "good");
        await Download(handler, mirror: "https://gh-proxy.com/");
        Assert.Equal([Second], handler.Requests);
    }
}
