using System.Text.Json;
using VoxlClient.Core.Protocol;
using VoxlClient.Core.Storage;
using Xunit;

namespace VoxlClient.Tests;

public class MultiProtocolTests
{
    [Fact]
    public void RemoteEndpointResolver_Vnc_HandlesDefaultsAndDisplayNumber()
    {
        Assert.True(RemoteEndpointResolver.TryResolveTcp("10.0.0.5", DesktopProtocol.Vnc, out var ep1, out _));
        Assert.Equal("10.0.0.5", ep1!.Host);
        Assert.Equal(5900, ep1.Port);
        Assert.Equal("vnc://10.0.0.5:5900", ep1.DisplayUri);

        Assert.True(RemoteEndpointResolver.TryResolveTcp("10.0.0.5:1", DesktopProtocol.Vnc, out var ep2, out _));
        Assert.Equal(5901, ep2!.Port);

        Assert.True(RemoteEndpointResolver.TryResolveTcp("vnc://my-mac.local:5902", DesktopProtocol.Vnc, out var ep3, out _));
        Assert.Equal("my-mac.local", ep3!.Host);
        Assert.Equal(5902, ep3.Port);
    }

    [Fact]
    public void RemoteEndpointResolver_Rdp_HandlesDefaultsAndCustomPort()
    {
        Assert.True(RemoteEndpointResolver.TryResolveTcp("win.local", DesktopProtocol.Rdp, out var ep1, out _));
        Assert.Equal("win.local", ep1!.Host);
        Assert.Equal(3389, ep1.Port);
        Assert.Equal("rdp://win.local:3389", ep1.DisplayUri);

        Assert.True(RemoteEndpointResolver.TryResolveTcp("rdp://192.168.1.10:3390", DesktopProtocol.Rdp, out var ep2, out _));
        Assert.Equal(3390, ep2!.Port);

        Assert.False(RemoteEndpointResolver.TryResolveTcp("   ", DesktopProtocol.Rdp, out _, out var err));
        Assert.False(string.IsNullOrEmpty(err));
    }

    [Fact]
    public void RfbDes_EncryptChallenge_ProducesDeterministic16ByteResponse()
    {
        byte[] challenge =
        [
            0x01, 0x23, 0x45, 0x67, 0x89, 0xAB, 0xCD, 0xEF,
            0xFE, 0xDC, 0xBA, 0x98, 0x76, 0x54, 0x32, 0x10
        ];

        var r1 = RfbDes.EncryptChallenge("secret12", challenge);
        var r2 = RfbDes.EncryptChallenge("secret12", challenge);
        var r3 = RfbDes.EncryptChallenge("secret12extra", challenge); // RFB uses first 8 chars
        var r4 = RfbDes.EncryptChallenge("other", challenge);

        Assert.Equal(16, r1.Length);
        Assert.Equal(r1, r2);
        Assert.Equal(r1, r3);
        Assert.NotEqual(r1, r4);
    }

    [Fact]
    public void HostProfile_RoundTripsProtocolAndDomain()
    {
        var profile = new HostProfile
        {
            Name = "Office Win11",
            Protocol = DesktopProtocol.Rdp,
            Address = "10.211.55.3",
            Username = "percy",
            Domain = "CORP"
        };

        var json = JsonSerializer.Serialize(profile);
        var back = JsonSerializer.Deserialize<HostProfile>(json);

        Assert.NotNull(back);
        Assert.Equal(DesktopProtocol.Rdp, back!.Protocol);
        Assert.Equal("CORP", back.Domain);

        // Legacy JSON without Protocol field defaults to Voxl
        var legacy = JsonSerializer.Deserialize<HostProfile>("{\"Name\":\"Old\",\"Address\":\"ws://127.0.0.1:6901/ws\"}");
        Assert.Equal(DesktopProtocol.Voxl, legacy!.Protocol);
    }

    [Fact]
    public async Task RdpSessionClient_LoadsNativeShimAndReportsConnectFailureCleanly()
    {
        if (!RdpSessionClient.IsBackendAvailable)
            return; // Skip gracefully when running without bundled libvoxl_freerdp

        Assert.Contains("FreeRDP 3", RdpSessionClient.DescribeBackend());
        await using var client = new RdpSessionClient();
        var statuses = new List<string>();
        var gotFailure = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        client.StatusChanged += s =>
        {
            lock (statuses) statuses.Add(s);
            if (s.Contains("连接失败", StringComparison.Ordinal) || s.Contains("连接异常", StringComparison.Ordinal))
                gotFailure.TrySetResult(true);
        };

        await client.StartAsync(
            new ResolvedTcpEndpoint("127.0.0.1", 1, "rdp://127.0.0.1:1"),
            "user", "pass", "", ignoreTlsErrors: true, autoReconnect: false);

        var completed = await Task.WhenAny(gotFailure.Task, Task.Delay(5000));
        await client.DisconnectAsync();

        Assert.Same(gotFailure.Task, completed);
        Assert.False(client.IsConnected);
    }
}
