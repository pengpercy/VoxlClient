using System.Buffers.Binary;
using System.Text.Json;
using VoxlClient.Core.Protocol;
using VoxlClient.Core.Storage;
using VoxlClient.Core.Video;

namespace VoxlClient.Tests;

public class VoxlCoreTests
{
    [Fact]
    public void VideoHeader_ParsesBigEndianFields()
    {
        var raw = new byte[20];
        raw[0] = VoxlBinType.Video;
        raw[1] = 0x01; // keyframe
        BinaryPrimitives.WriteUInt32BigEndian(raw.AsSpan(2, 4), 42u);
        BinaryPrimitives.WriteUInt32BigEndian(raw.AsSpan(6, 4), 125u); // 12.5 ms
        raw[10] = 2; // stripe index
        raw[12] = 4; // parts count

        Assert.True(VideoHeader.TryParse(raw, out var header));
        Assert.True(header.IsKeyFrame);
        Assert.Equal(42u, header.FrameId);
        Assert.Equal(12.5, header.PipeMs, 2);
        Assert.Equal((byte)2, header.StripeIndex);
        Assert.Equal((byte)4, header.PartsCount);
    }

    [Fact]
    public void CursorPacket_ParsesHeaderAndRgba()
    {
        var raw = new byte[CursorPacket.HeaderSize + 16]; // 2x2 RGBA
        raw[0] = VoxlBinType.Cursor;
        BinaryPrimitives.WriteUInt16BigEndian(raw.AsSpan(2, 2), 2);
        BinaryPrimitives.WriteUInt16BigEndian(raw.AsSpan(4, 2), 2);
        BinaryPrimitives.WriteUInt16BigEndian(raw.AsSpan(6, 2), 1);
        BinaryPrimitives.WriteUInt16BigEndian(raw.AsSpan(8, 2), 1);
        BinaryPrimitives.WriteUInt32BigEndian(raw.AsSpan(10, 4), 99u);
        raw[CursorPacket.HeaderSize] = 0xFF;

        Assert.True(CursorPacket.TryParse(raw, out var cursor));
        Assert.Equal((ushort)2, cursor.Width);
        Assert.Equal((ushort)2, cursor.Height);
        Assert.Equal((ushort)1, cursor.HotX);
        Assert.Equal((ushort)1, cursor.HotY);
        Assert.Equal(99u, cursor.Serial);
        Assert.Equal(16, cursor.RgbaPixels.Length);
        Assert.Equal((byte)0xFF, cursor.RgbaPixels[0]);
    }

    [Theory]
    [InlineData("http://1.2.3.4:6901", null, "secret", "ws://1.2.3.4:6901/ws", "Bearer secret")]
    [InlineData("https://vps.example.com/?token=tok123", null, "", "wss://vps.example.com/ws?token=tok123", "Bearer tok123")]
    [InlineData("127.0.0.1:6901", "admin", "pw", "wss://127.0.0.1:6901/ws", "Basic YWRtaW46cHc=")]
    [InlineData("wss://vps.example.com/custom/ws", null, null, "wss://vps.example.com/custom/ws", null)]
    public void EndpointResolver_NormalizesAddressAndAuth(
        string input, string? user, string? pass, string expectedUri, string? expectedAuth)
    {
        var ok = VoxlEndpointResolver.TryResolve(input, user, pass, out var resolved, out var error);
        Assert.True(ok, error);
        Assert.Equal(expectedUri, resolved.WebSocketUri.ToString());
        Assert.Equal(expectedAuth, resolved.AuthorizationHeaderValue);
    }

    [Fact]
    public void EndpointResolver_BareHost_ProducesWssThenWsCandidates()
    {
        var ok = VoxlEndpointResolver.TryResolveCandidates("tencent-derp:6901", null, "pw", out var candidates, out var error);
        Assert.True(ok, error);
        Assert.Equal(2, candidates.Count);
        Assert.Equal("wss://tencent-derp:6901/ws", candidates[0].WebSocketUri.ToString());
        Assert.Equal("ws://tencent-derp:6901/ws", candidates[1].WebSocketUri.ToString());
    }

    [Fact]
    public void AnnexBParser_ExtractsSpsPpsAndConvertsToAvcc()
    {
        // 4-byte start code SPS + 3-byte start code PPS + 4-byte start code IDR
        byte[] stream =
        [
            0x00, 0x00, 0x00, 0x01, 0x67, 0x64, 0x00, 0x28,
            0x00, 0x00, 0x01, 0x68, 0xEE, 0x3C,
            0x00, 0x00, 0x00, 0x01, 0x65, 0x88, 0x84, 0x21, 0xA0
        ];

        Assert.True(AnnexBParser.TryExtractParameterSets(stream, out var sps, out var pps));
        Assert.Equal([0x67, 0x64, 0x00, 0x28], sps);
        Assert.Equal([0x68, 0xEE, 0x3C], pps);

        var units = new List<NalUnit>();
        AnnexBParser.ParseNalUnits(stream, units);
        Assert.Equal(3, units.Count);

        var avcc = new byte[64];
        var len = AnnexBParser.ConvertToAvcc(stream, units, ref avcc);
        Assert.Equal(4 + 5, len);
        Assert.Equal(5u, BinaryPrimitives.ReadUInt32BigEndian(avcc.AsSpan(0, 4)));
        Assert.Equal((byte)0x65, avcc[4]);
    }

    [Fact]
    public void X11KeysymMapper_MapsMacCommandToLinuxControl()
    {
        // macOS viewer -> Linux desktop: LeftMeta/LWin should map to Control_L
        var ks = X11KeysymMapper.FromKeyName("LWin", shift: false, localIsMac: true, remoteIsMac: false);
        Assert.Equal(X11KeysymMapper.XK_Control_L, ks);

        // Printable letters & Unicode
        Assert.Equal((uint)'a', X11KeysymMapper.FromKeyName("A", shift: false, localIsMac: true, remoteIsMac: false));
        Assert.Equal((uint)'A', X11KeysymMapper.FromKeyName("A", shift: true, localIsMac: true, remoteIsMac: false));
        Assert.Equal(0x01004E2Du, X11KeysymMapper.FromCodePoint('中'));
    }

    [Fact]
    public void HostStore_RoundTripsProfiles()
    {
        var tempFile = Path.Combine(Path.GetTempPath(), $"voxl-hosts-{Guid.NewGuid():N}.json");
        try
        {
            var store = new HostStore(tempFile);
            var profiles = new List<HostProfile>
            {
                new() { Name = "HK VPS", Address = "wss://hk.example.com/ws", Password = "secret", AutoResize = true }
            };

            store.Save(profiles);
            var loaded = store.Load();

            Assert.Single(loaded);
            Assert.Equal("HK VPS", loaded[0].Name);
            Assert.Equal("wss://hk.example.com/ws", loaded[0].Address);
            Assert.Equal("secret", loaded[0].Password);
        }
        finally
        {
            if (File.Exists(tempFile))
                File.Delete(tempFile);
        }
    }

    [Fact]
    public void HelloMessage_DeserializesViaSourceGenContext()
    {
        const string json = """
        {"t":"hello","w":1920,"h":1080,"os":"linux","audio":true,"stripes":[[0,540],[540,540]],"resize":{"scale":1.0}}
        """;
        var dto = JsonSerializer.Deserialize(json, VoxlJsonContext.Default.ServerMessageDto);
        Assert.NotNull(dto);
        Assert.Equal("hello", dto.Type);
        Assert.Equal(1920, dto.Width);
        Assert.Equal(1080, dto.Height);
        var stripes = dto.GetStripeLayouts();
        Assert.Equal(2, stripes.Length);
        Assert.Equal(new StripeLayout(540, 540), stripes[1]);
    }

    [Fact]
    public async Task LiveServer_ConnectsAndDecodesH264Frame_WhenEnvConfigured()
    {
        var url = Environment.GetEnvironmentVariable("VOXL_LIVE_URL");
        var password = Environment.GetEnvironmentVariable("VOXL_LIVE_PASSWORD");
        if (string.IsNullOrWhiteSpace(url))
            return;

        Assert.True(VoxlEndpointResolver.TryResolve(url, null, password, out var endpoint, out var err), err);

        await using var client = new VoxlSessionClient();
        var helloTcs = new TaskCompletionSource<ServerMessageDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        var frameTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var statuses = new List<string>();

        client.StatusChanged += s => { lock (statuses) statuses.Add(s); };
        client.HelloReceived += h => helloTcs.TrySetResult(h);
        client.FrameReady += () => frameTcs.TrySetResult(true);

        await client.StartAsync(endpoint, autoReconnect: false, ignoreTlsErrors: true);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        ServerMessageDto hello;
        try
        {
            hello = await helloTcs.Task.WaitAsync(cts.Token);
        }
        catch (Exception ex)
        {
            throw new Xunit.Sdk.XunitException($"Hello timeout/failed ({ex.Message}). Statuses: {string.Join(" | ", statuses)}");
        }
        Assert.True(hello.Width > 0 && hello.Height > 0, $"Invalid desktop size: {hello.Width}x{hello.Height}");

        bool gotFrame;
        try
        {
            gotFrame = await frameTcs.Task.WaitAsync(cts.Token);
        }
        catch (Exception ex)
        {
            throw new Xunit.Sdk.XunitException($"Frame timeout/failed ({ex.Message}). Hello={hello.Width}x{hello.Height}. Statuses: {string.Join(" | ", statuses)}");
        }
        Assert.True(gotFrame);
        Assert.Equal(hello.Width, client.Decoder.Width);
        Assert.Equal(hello.Height, client.Decoder.Height);

        await client.DisconnectAsync();
    }
}
