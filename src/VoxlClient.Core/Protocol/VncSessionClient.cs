using System.Buffers.Binary;
using System.Diagnostics;
using System.IO.Compression;
using System.Net.Sockets;
using System.Text;
using System.Threading.Channels;
using VoxlClient.Core.Storage;

namespace VoxlClient.Core.Protocol;

/// <summary>
/// Built-in pure managed C# RFB 3.3 / 3.8 (VNC) client.
/// Zero external native dependencies, 100% NativeAOT-compatible across macOS, Windows, and Linux.
/// Supports None &amp; VNC Auth (DES), Raw, CopyRect, Hextile, Zlib, DesktopSize, input, and clipboard.
/// </summary>
public sealed class VncSessionClient : IRemoteSessionClient
{
    private const int EncRaw = 0;
    private const int EncCopyRect = 1;
    private const int EncHextile = 5;
    private const int EncZlib = 6;
    private const int EncDesktopSize = -223;

    private readonly object _fbLock = new();
    private byte[] _framebuffer = [];
    private int _fbWidth;
    private int _fbHeight;
    private int _fbStride;

    private readonly Channel<byte[]> _sendChannel = Channel.CreateUnbounded<byte[]>(
        new UnboundedChannelOptions { SingleReader = true, SingleWriter = false });

    private CancellationTokenSource? _cts;
    private CancellationTokenSource? _retryDelayCts;
    private Task? _runTask;
    private volatile bool _connected;
    private volatile bool _forceFullUpdate = true;
    private int _buttonMask;
    private int _lastMouseX;
    private int _lastMouseY;

    // Stats
    private long _statFrames;
    private long _statBytes;
    private double _statDecodeMs;
    private long _statWindowStartTicks;

    public DesktopProtocol Protocol => DesktopProtocol.Vnc;
    public bool IsConnected => _connected;
    public int DesktopWidth => _fbWidth;
    public int DesktopHeight => _fbHeight;
    public int FrameWidth => _fbWidth;
    public int FrameHeight => _fbHeight;
    public string RemoteOs => "vnc";
    public bool RemoteIsMac => false;
    public bool IsReadOnly => false;
    public bool SupportsResize => false;
    public bool SupportsFiles => false;
    public double ResizeScale => 1.0;
    public FilesConfig? Files => null;

    public event Action<string>? StatusChanged;
    public event Action<bool>? ConnectionStateChanged;
    public event Action<ServerMessageDto>? HelloReceived;
    public event Action? FrameReady;
    public event Action<CursorPacket>? CursorReceived { add { } remove { } }
    public event Action<string>? ClipboardTextReceived;
    public event Action<SessionStats>? StatsUpdated;

    public Task StartAsync(ResolvedTcpEndpoint endpoint, string password, bool autoReconnect)
    {
        StopInternal();
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        _runTask = Task.Run(() => SessionLoopAsync(endpoint, password, autoReconnect, ct), ct);
        return Task.CompletedTask;
    }

    public void RetryNow()
    {
        try { _retryDelayCts?.Cancel(); } catch { }
    }

    public unsafe bool CopyFramebufferTo(IntPtr destPtr, int destStride, int destWidth, int destHeight)
    {
        lock (_fbLock)
        {
            if (_framebuffer.Length == 0 || _fbWidth <= 0 || _fbHeight <= 0)
                return false;
            int copyW = Math.Min(_fbWidth, destWidth);
            int copyH = Math.Min(_fbHeight, destHeight);
            int copyBytes = copyW * 4;
            fixed (byte* srcBase = _framebuffer)
            {
                byte* dstBase = (byte*)destPtr;
                for (int y = 0; y < copyH; y++)
                {
                    Buffer.MemoryCopy(srcBase + y * _fbStride, dstBase + y * destStride, destStride, copyBytes);
                }
            }
            return true;
        }
    }

    public void SendMouseMove(int x, int y)
    {
        _lastMouseX = Math.Clamp(x, 0, Math.Max(0, _fbWidth - 1));
        _lastMouseY = Math.Clamp(y, 0, Math.Max(0, _fbHeight - 1));
        EnqueuePointerEvent(_lastMouseX, _lastMouseY, _buttonMask);
    }

    public void SendMouseButton(int x11Button, bool down)
    {
        int bit = x11Button switch
        {
            1 => 0x01, // Left
            2 => 0x02, // Middle
            3 => 0x04, // Right
            _ => 0
        };
        if (bit == 0) return;
        if (down) _buttonMask |= bit;
        else _buttonMask &= ~bit;
        EnqueuePointerEvent(_lastMouseX, _lastMouseY, _buttonMask);
    }

    public void SendScroll(double dx, double dy)
    {
        if (dy > 0) PulseWheel(0x08);      // Button 4 (up)
        else if (dy < 0) PulseWheel(0x10); // Button 5 (down)
        if (dx < 0) PulseWheel(0x20);      // Button 6 (left)
        else if (dx > 0) PulseWheel(0x40); // Button 7 (right)
    }

    private void PulseWheel(int bit)
    {
        EnqueuePointerEvent(_lastMouseX, _lastMouseY, _buttonMask | bit);
        EnqueuePointerEvent(_lastMouseX, _lastMouseY, _buttonMask);
    }

    private void EnqueuePointerEvent(int x, int y, int mask)
    {
        if (!_connected) return;
        var buf = new byte[6];
        buf[0] = 5; // PointerEvent
        buf[1] = (byte)mask;
        BinaryPrimitives.WriteUInt16BigEndian(buf.AsSpan(2), (ushort)Math.Clamp(x, 0, 65535));
        BinaryPrimitives.WriteUInt16BigEndian(buf.AsSpan(4), (ushort)Math.Clamp(y, 0, 65535));
        _sendChannel.Writer.TryWrite(buf);
    }

    public void SendKey(uint keysym, bool down)
    {
        if (!_connected) return;
        var buf = new byte[8];
        buf[0] = 4; // KeyEvent
        buf[1] = (byte)(down ? 1 : 0);
        BinaryPrimitives.WriteUInt32BigEndian(buf.AsSpan(4), keysym);
        _sendChannel.Writer.TryWrite(buf);
    }

    public void SendReleaseAll()
    {
        _buttonMask = 0;
        EnqueuePointerEvent(_lastMouseX, _lastMouseY, 0);
    }

    public void SendClipboardText(string text)
    {
        if (!_connected || text is null) return;
        var bytes = Encoding.Latin1.GetBytes(text);
        var buf = new byte[8 + bytes.Length];
        buf[0] = 6; // ClientCutText
        BinaryPrimitives.WriteUInt32BigEndian(buf.AsSpan(4), (uint)bytes.Length);
        bytes.CopyTo(buf.AsSpan(8));
        _sendChannel.Writer.TryWrite(buf);
    }

    public void SendResize(int width, int height) { }
    public void SendDisplay(int displayId) { }

    public void RequestKeyframe()
    {
        _forceFullUpdate = true;
        if (_connected) EnqueueUpdateRequest(incremental: false);
    }

    private void EnqueueUpdateRequest(bool incremental)
    {
        var buf = new byte[10];
        buf[0] = 3; // FramebufferUpdateRequest
        buf[1] = (byte)(incremental ? 1 : 0);
        BinaryPrimitives.WriteUInt16BigEndian(buf.AsSpan(2), 0);
        BinaryPrimitives.WriteUInt16BigEndian(buf.AsSpan(4), 0);
        BinaryPrimitives.WriteUInt16BigEndian(buf.AsSpan(6), (ushort)Math.Clamp(_fbWidth, 0, 65535));
        BinaryPrimitives.WriteUInt16BigEndian(buf.AsSpan(8), (ushort)Math.Clamp(_fbHeight, 0, 65535));
        _sendChannel.Writer.TryWrite(buf);
    }

    private async Task SessionLoopAsync(ResolvedTcpEndpoint endpoint, string password, bool autoReconnect, CancellationToken ct)
    {
        var attempt = 0;
        while (!ct.IsCancellationRequested)
        {
            attempt++;
            string? lastFailure = null;
            using var tcp = new TcpClient { NoDelay = true };
            try
            {
                StatusChanged?.Invoke(attempt == 1
                    ? $"正在连接 {endpoint.DisplayUri}…"
                    : $"正在重连 {endpoint.DisplayUri}（第 {attempt} 次）…");

                using (var connectCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    connectCts.CancelAfter(TimeSpan.FromSeconds(10));
                    await tcp.ConnectAsync(endpoint.Host, endpoint.Port, connectCts.Token);
                }

                await using var stream = tcp.GetStream();
                var (w, h, serverName) = await HandshakeAsync(stream, password, ct);
                ResizeFramebuffer(w, h);

                attempt = 0;
                _connected = true;
                _forceFullUpdate = true;
                _statWindowStartTicks = Stopwatch.GetTimestamp();
                ConnectionStateChanged?.Invoke(true);
                StatusChanged?.Invoke($"已连接 · {w}×{h} (VNC)");
                HelloReceived?.Invoke(new ServerMessageDto
                {
                    Type = "hello",
                    Width = w,
                    Height = h,
                    Os = string.IsNullOrWhiteSpace(serverName) ? "vnc" : "vnc"
                });

                using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                var sendTask = SendLoopAsync(stream, linkedCts.Token);
                var statsTask = StatsLoopAsync(linkedCts.Token);
                try
                {
                    await SendSetPixelFormatAndEncodingsAsync(stream, linkedCts.Token);
                    EnqueueUpdateRequest(incremental: false);
                    await ReceiveLoopAsync(stream, linkedCts.Token);
                }
                finally
                {
                    linkedCts.Cancel();
                    try { await sendTask; } catch { }
                    try { await statsTask; } catch { }
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (OperationCanceledException)
            {
                lastFailure = "连接超时（10 秒未响应）";
                StatusChanged?.Invoke(lastFailure);
            }
            catch (Exception ex)
            {
                lastFailure = $"VNC 连接异常：{ex.Message}";
                StatusChanged?.Invoke(lastFailure);
            }
            finally
            {
                _connected = false;
                _buttonMask = 0;
                while (_sendChannel.Reader.TryRead(out _)) { }
                ConnectionStateChanged?.Invoke(false);
            }

            if (!autoReconnect || ct.IsCancellationRequested)
                break;

            var delaySeconds = Math.Min(5, Math.Max(1, attempt));
            var prefix = string.IsNullOrEmpty(lastFailure) ? "连接已断开" : lastFailure;
            using var delayCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            _retryDelayCts = delayCts;
            try
            {
                for (var remaining = delaySeconds; remaining > 0; remaining--)
                {
                    StatusChanged?.Invoke($"{prefix} · {remaining} 秒后自动重连（第 {attempt + 1} 次）…");
                    await Task.Delay(1000, delayCts.Token);
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (OperationCanceledException)
            {
                // User requested immediate retry
            }
            finally
            {
                _retryDelayCts = null;
            }
        }

        StatusChanged?.Invoke("未连接");
    }

    private static async Task<(int width, int height, string name)> HandshakeAsync(NetworkStream stream, string password, CancellationToken ct)
    {
        var verBuf = new byte[12];
        await ReadExactAsync(stream, verBuf, ct);
        var serverVer = Encoding.ASCII.GetString(verBuf);
        if (!serverVer.StartsWith("RFB ", StringComparison.Ordinal))
            throw new InvalidOperationException($"不支持的 VNC 协议版本：{serverVer.Trim()}");

        int minor = int.TryParse(serverVer.AsSpan(8, 3), out var m) ? m : 3;
        bool use38 = minor >= 8;
        var replyVer = Encoding.ASCII.GetBytes(use38 ? "RFB 003.008\n" : "RFB 003.003\n");
        await stream.WriteAsync(replyVer, ct);

        if (use38)
        {
            var countBuf = new byte[1];
            await ReadExactAsync(stream, countBuf, ct);
            int secCount = countBuf[0];
            if (secCount == 0)
                throw new InvalidOperationException(await ReadReasonAsync(stream, ct));

            var secTypes = new byte[secCount];
            await ReadExactAsync(stream, secTypes, ct);

            byte chosen = 0;
            if (Array.IndexOf(secTypes, (byte)1) >= 0 && string.IsNullOrEmpty(password)) chosen = 1;
            else if (Array.IndexOf(secTypes, (byte)2) >= 0) chosen = 2;
            else if (Array.IndexOf(secTypes, (byte)1) >= 0) chosen = 1;
            else throw new NotSupportedException($"服务端不支持 None 或 VNC 密码认证（返回类型：{string.Join(",", secTypes)}）");

            await stream.WriteAsync(new[] { chosen }, ct);

            if (chosen == 2)
                await PerformVncAuthAsync(stream, password, ct);

            var secResult = new byte[4];
            await ReadExactAsync(stream, secResult, ct);
            if (BinaryPrimitives.ReadUInt32BigEndian(secResult) != 0)
                throw new UnauthorizedAccessException($"VNC 认证失败：{await ReadReasonAsync(stream, ct)}");
        }
        else
        {
            var secBuf = new byte[4];
            await ReadExactAsync(stream, secBuf, ct);
            uint secType = BinaryPrimitives.ReadUInt32BigEndian(secBuf);
            if (secType == 0)
                throw new InvalidOperationException(await ReadReasonAsync(stream, ct));
            if (secType == 2)
            {
                await PerformVncAuthAsync(stream, password, ct);
                var res = new byte[4];
                await ReadExactAsync(stream, res, ct);
                if (BinaryPrimitives.ReadUInt32BigEndian(res) != 0)
                    throw new UnauthorizedAccessException("VNC 认证失败");
            }
            else if (secType != 1)
            {
                throw new NotSupportedException($"不支持的 RFB 3.3 安全类型：{secType}");
            }
        }

        // ClientInit (shared = 1)
        await stream.WriteAsync(new byte[] { 1 }, ct);

        // ServerInit
        var initBuf = new byte[24];
        await ReadExactAsync(stream, initBuf, ct);
        int width = BinaryPrimitives.ReadUInt16BigEndian(initBuf.AsSpan(0));
        int height = BinaryPrimitives.ReadUInt16BigEndian(initBuf.AsSpan(2));
        uint nameLen = BinaryPrimitives.ReadUInt32BigEndian(initBuf.AsSpan(20));
        var nameBytes = nameLen > 0 && nameLen < 4096 ? new byte[nameLen] : [];
        if (nameBytes.Length > 0) await ReadExactAsync(stream, nameBytes, ct);
        var name = nameBytes.Length > 0 ? Encoding.UTF8.GetString(nameBytes) : "";

        return (Math.Max(1, width), Math.Max(1, height), name);
    }

    private static async Task PerformVncAuthAsync(NetworkStream stream, string password, CancellationToken ct)
    {
        var challenge = new byte[16];
        await ReadExactAsync(stream, challenge, ct);
        var response = RfbDes.EncryptChallenge(password, challenge);
        await stream.WriteAsync(response, ct);
    }

    private static async Task<string> ReadReasonAsync(NetworkStream stream, CancellationToken ct)
    {
        var lenBuf = new byte[4];
        await ReadExactAsync(stream, lenBuf, ct);
        uint len = Math.Min(1024u, BinaryPrimitives.ReadUInt32BigEndian(lenBuf));
        var buf = new byte[len];
        if (len > 0) await ReadExactAsync(stream, buf, ct);
        return Encoding.UTF8.GetString(buf);
    }

    private static async Task SendSetPixelFormatAndEncodingsAsync(NetworkStream stream, CancellationToken ct)
    {
        // SetPixelFormat: 32bpp, 24 depth, little-endian BGRA (R=16, G=8, B=0)
        var pf = new byte[20];
        pf[0] = 0; // SetPixelFormat
        pf[4] = 32; // bpp
        pf[5] = 24; // depth
        pf[6] = 0;  // little-endian
        pf[7] = 1;  // true-color
        BinaryPrimitives.WriteUInt16BigEndian(pf.AsSpan(8), 255);  // red-max
        BinaryPrimitives.WriteUInt16BigEndian(pf.AsSpan(10), 255); // green-max
        BinaryPrimitives.WriteUInt16BigEndian(pf.AsSpan(12), 255); // blue-max
        pf[14] = 16; // red-shift
        pf[15] = 8;  // green-shift
        pf[16] = 0;  // blue-shift
        await stream.WriteAsync(pf, ct);

        // SetEncodings: Zlib, Hextile, CopyRect, Raw, DesktopSize
        int[] encs = [EncZlib, EncHextile, EncCopyRect, EncRaw, EncDesktopSize];
        var encMsg = new byte[4 + encs.Length * 4];
        encMsg[0] = 2; // SetEncodings
        BinaryPrimitives.WriteUInt16BigEndian(encMsg.AsSpan(2), (ushort)encs.Length);
        for (int i = 0; i < encs.Length; i++)
            BinaryPrimitives.WriteInt32BigEndian(encMsg.AsSpan(4 + i * 4), encs[i]);
        await stream.WriteAsync(encMsg, ct);
    }

    private void ResizeFramebuffer(int width, int height)
    {
        lock (_fbLock)
        {
            _fbWidth = Math.Max(1, width);
            _fbHeight = Math.Max(1, height);
            _fbStride = _fbWidth * 4;
            _framebuffer = new byte[_fbStride * _fbHeight];
        }
    }

    private async Task SendLoopAsync(NetworkStream stream, CancellationToken ct)
    {
        var reader = _sendChannel.Reader;
        while (await reader.WaitToReadAsync(ct))
        {
            while (reader.TryRead(out var msg))
                await stream.WriteAsync(msg, ct);
        }
    }

    private async Task ReceiveLoopAsync(NetworkStream stream, CancellationToken ct)
    {
        var header = new byte[12];
        var rectHeader = new byte[12];
        using var zlibInput = new MemoryStream();
        ZLibStream? zlib = null;
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var msgType = new byte[1];
                await ReadExactAsync(stream, msgType, ct);
                switch (msgType[0])
                {
                    case 0: // FramebufferUpdate
                    {
                        var t0 = Stopwatch.GetTimestamp();
                        await ReadExactAsync(stream, header.AsMemory(0, 3), ct);
                        int rectCount = BinaryPrimitives.ReadUInt16BigEndian(header.AsSpan(1));
                        for (int i = 0; i < rectCount; i++)
                        {
                            await ReadExactAsync(stream, rectHeader, ct);
                            int x = BinaryPrimitives.ReadUInt16BigEndian(rectHeader.AsSpan(0));
                            int y = BinaryPrimitives.ReadUInt16BigEndian(rectHeader.AsSpan(2));
                            int w = BinaryPrimitives.ReadUInt16BigEndian(rectHeader.AsSpan(4));
                            int h = BinaryPrimitives.ReadUInt16BigEndian(rectHeader.AsSpan(6));
                            int enc = BinaryPrimitives.ReadInt32BigEndian(rectHeader.AsSpan(8));

                            switch (enc)
                            {
                                case EncRaw:
                                    await ReadRawRectAsync(stream, x, y, w, h, ct);
                                    break;
                                case EncCopyRect:
                                    await ReadCopyRectAsync(stream, x, y, w, h, ct);
                                    break;
                                case EncHextile:
                                    await ReadHextileRectAsync(stream, x, y, w, h, ct);
                                    break;
                                case EncZlib:
                                    zlib = await ReadZlibRectAsync(stream, x, y, w, h, zlibInput, zlib, ct);
                                    break;
                                case EncDesktopSize:
                                    ResizeFramebuffer(w, h);
                                    _forceFullUpdate = true;
                                    break;
                                default:
                                    throw new NotSupportedException($"不支持的 VNC 编码：{enc}");
                            }
                        }

                        _statFrames++;
                        _statDecodeMs += Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
                        FrameReady?.Invoke();

                        bool incremental = !_forceFullUpdate;
                        _forceFullUpdate = false;
                        EnqueueUpdateRequest(incremental);
                        break;
                    }
                    case 1: // SetColourMapEntries (skip)
                    {
                        await ReadExactAsync(stream, header.AsMemory(0, 5), ct);
                        int count = BinaryPrimitives.ReadUInt16BigEndian(header.AsSpan(3));
                        var skip = new byte[count * 6];
                        if (skip.Length > 0) await ReadExactAsync(stream, skip, ct);
                        break;
                    }
                    case 2: // Bell
                        break;
                    case 3: // ServerCutText
                    {
                        await ReadExactAsync(stream, header.AsMemory(0, 7), ct);
                        uint len = BinaryPrimitives.ReadUInt32BigEndian(header.AsSpan(3));
                        var textBuf = new byte[len];
                        if (len > 0) await ReadExactAsync(stream, textBuf, ct);
                        ClipboardTextReceived?.Invoke(Encoding.Latin1.GetString(textBuf));
                        break;
                    }
                }
            }
        }
        finally
        {
            zlib?.Dispose();
        }
    }

    private async Task ReadRawRectAsync(NetworkStream stream, int x, int y, int w, int h, CancellationToken ct)
    {
        int byteLen = w * h * 4;
        var buf = new byte[byteLen];
        await ReadExactAsync(stream, buf, ct);
        Interlocked.Add(ref _statBytes, byteLen);
        BlitPixels(x, y, w, h, buf);
    }

    private async Task ReadCopyRectAsync(NetworkStream stream, int x, int y, int w, int h, CancellationToken ct)
    {
        var srcBuf = new byte[4];
        await ReadExactAsync(stream, srcBuf, ct);
        int srcX = BinaryPrimitives.ReadUInt16BigEndian(srcBuf.AsSpan(0));
        int srcY = BinaryPrimitives.ReadUInt16BigEndian(srcBuf.AsSpan(2));
        lock (_fbLock)
        {
            if (_fbWidth <= 0 || _fbHeight <= 0) return;
            int cw = Math.Min(w, Math.Min(_fbWidth - x, _fbWidth - srcX));
            int ch = Math.Min(h, Math.Min(_fbHeight - y, _fbHeight - srcY));
            if (cw <= 0 || ch <= 0) return;
            int rowBytes = cw * 4;
            var tmp = new byte[rowBytes * ch];
            for (int r = 0; r < ch; r++)
                Buffer.BlockCopy(_framebuffer, (srcY + r) * _fbStride + srcX * 4, tmp, r * rowBytes, rowBytes);
            for (int r = 0; r < ch; r++)
                Buffer.BlockCopy(tmp, r * rowBytes, _framebuffer, (y + r) * _fbStride + x * 4, rowBytes);
        }
    }

    private async Task<ZLibStream> ReadZlibRectAsync(
        NetworkStream stream, int x, int y, int w, int h,
        MemoryStream zlibInput, ZLibStream? zlib, CancellationToken ct)
    {
        var lenBuf = new byte[4];
        await ReadExactAsync(stream, lenBuf, ct);
        int compLen = (int)BinaryPrimitives.ReadUInt32BigEndian(lenBuf);
        var comp = new byte[compLen];
        if (compLen > 0) await ReadExactAsync(stream, comp, ct);
        Interlocked.Add(ref _statBytes, compLen);

        // Append compressed chunk while preserving ZLibStream continuous dictionary state
        long readPos = zlibInput.Position;
        zlibInput.Seek(0, SeekOrigin.End);
        zlibInput.Write(comp, 0, compLen);
        zlibInput.Position = readPos;
        zlib ??= new ZLibStream(zlibInput, CompressionMode.Decompress, leaveOpen: true);

        int rawLen = w * h * 4;
        var raw = new byte[rawLen];
        int total = 0;
        while (total < rawLen)
        {
            int n = zlib.Read(raw, total, rawLen - total);
            if (n == 0) break;
            total += n;
        }
        BlitPixels(x, y, w, h, raw);
        if (zlibInput.Position == zlibInput.Length)
        {
            zlibInput.SetLength(0);
            zlibInput.Position = 0;
        }
        return zlib;
    }

    private async Task ReadHextileRectAsync(NetworkStream stream, int rx, int ry, int rw, int rh, CancellationToken ct)
    {
        var bg = new byte[4];
        var fg = new byte[4];
        var subEncBuf = new byte[1];
        var subCountBuf = new byte[1];
        var tileRaw = new byte[16 * 16 * 4];
        var subBuf = new byte[255 * 6];

        for (int ty = 0; ty < rh; ty += 16)
        {
            int th = Math.Min(16, rh - ty);
            for (int tx = 0; tx < rw; tx += 16)
            {
                int tw = Math.Min(16, rw - tx);
                await ReadExactAsync(stream, subEncBuf, ct);
                byte subEnc = subEncBuf[0];

                if ((subEnc & 0x01) != 0) // Raw
                {
                    int len = tw * th * 4;
                    await ReadExactAsync(stream, tileRaw.AsMemory(0, len), ct);
                    Interlocked.Add(ref _statBytes, len);
                    BlitPixels(rx + tx, ry + ty, tw, th, tileRaw);
                    continue;
                }

                if ((subEnc & 0x02) != 0) await ReadExactAsync(stream, bg, ct);
                if ((subEnc & 0x04) != 0) await ReadExactAsync(stream, fg, ct);
                FillRect(rx + tx, ry + ty, tw, th, bg);

                if ((subEnc & 0x08) == 0) continue; // AnySubrects
                await ReadExactAsync(stream, subCountBuf, ct);
                int count = subCountBuf[0];
                bool colored = (subEnc & 0x10) != 0;
                int bytesPerSub = colored ? 6 : 2;
                int totalBytes = count * bytesPerSub;
                await ReadExactAsync(stream, subBuf.AsMemory(0, totalBytes), ct);
                Interlocked.Add(ref _statBytes, totalBytes);

                int idx = 0;
                for (int s = 0; s < count; s++)
                {
                    var color = fg;
                    if (colored)
                    {
                        fg[0] = subBuf[idx];
                        fg[1] = subBuf[idx + 1];
                        fg[2] = subBuf[idx + 2];
                        fg[3] = subBuf[idx + 3];
                        idx += 4;
                    }
                    int xy = subBuf[idx++];
                    int wh = subBuf[idx++];
                    int sx = (xy >> 4) & 0x0F;
                    int sy = xy & 0x0F;
                    int sw = ((wh >> 4) & 0x0F) + 1;
                    int sh = (wh & 0x0F) + 1;
                    FillRect(rx + tx + sx, ry + ty + sy, sw, sh, color);
                }
            }
        }
    }

    private void BlitPixels(int x, int y, int w, int h, byte[] src)
    {
        lock (_fbLock)
        {
            if (_fbWidth <= 0 || _fbHeight <= 0) return;
            int cw = Math.Min(w, _fbWidth - x);
            int ch = Math.Min(h, _fbHeight - y);
            if (cw <= 0 || ch <= 0 || x < 0 || y < 0) return;
            int rowBytes = cw * 4;
            for (int r = 0; r < ch; r++)
            {
                int srcOff = r * w * 4;
                int dstOff = (y + r) * _fbStride + x * 4;
                Buffer.BlockCopy(src, srcOff, _framebuffer, dstOff, rowBytes);
                // Force opaque alpha channel
                for (int i = dstOff + 3; i < dstOff + rowBytes; i += 4)
                    _framebuffer[i] = 255;
            }
        }
    }

    private void FillRect(int x, int y, int w, int h, byte[] bgra)
    {
        lock (_fbLock)
        {
            if (_fbWidth <= 0 || _fbHeight <= 0) return;
            int x0 = Math.Max(0, x);
            int y0 = Math.Max(0, y);
            int x1 = Math.Min(_fbWidth, x + w);
            int y1 = Math.Min(_fbHeight, y + h);
            byte b = bgra[0], g = bgra[1], r = bgra[2];
            for (int py = y0; py < y1; py++)
            {
                int row = py * _fbStride;
                for (int px = x0; px < x1; px++)
                {
                    int off = row + px * 4;
                    _framebuffer[off] = b;
                    _framebuffer[off + 1] = g;
                    _framebuffer[off + 2] = r;
                    _framebuffer[off + 3] = 255;
                }
            }
        }
    }

    private async Task StatsLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            await Task.Delay(1000, ct);
            var now = Stopwatch.GetTimestamp();
            var dt = Math.Max(0.001, Stopwatch.GetElapsedTime(_statWindowStartTicks, now).TotalSeconds);
            _statWindowStartTicks = now;
            var frames = Interlocked.Exchange(ref _statFrames, 0);
            var bytes = Interlocked.Exchange(ref _statBytes, 0);
            var decMs = _statDecodeMs;
            _statDecodeMs = 0;

            StatsUpdated?.Invoke(new SessionStats(
                Fps: frames / dt,
                Kbps: (bytes * 8.0) / 1000.0 / dt,
                DecodeMs: frames > 0 ? decMs / frames : 0,
                PipeMs: 0,
                Stripes: 1,
                DroppedFrames: 0,
                DecoderName: "RFB/VNC"));
        }
    }

    private static async Task ReadExactAsync(NetworkStream stream, Memory<byte> buffer, CancellationToken ct)
    {
        int offset = 0;
        while (offset < buffer.Length)
        {
            int n = await stream.ReadAsync(buffer[offset..], ct);
            if (n == 0) throw new EndOfStreamException("VNC 服务端关闭了连接");
            offset += n;
        }
    }

    public async Task DisconnectAsync()
    {
        StopInternal();
        if (_runTask is not null)
        {
            try { await _runTask; } catch { }
            _runTask = null;
        }
    }

    private void StopInternal()
    {
        try { _retryDelayCts?.Cancel(); } catch { }
        try { _cts?.Cancel(); } catch { }
        _cts?.Dispose();
        _cts = null;
    }

    public async ValueTask DisposeAsync() => await DisconnectAsync();
}
