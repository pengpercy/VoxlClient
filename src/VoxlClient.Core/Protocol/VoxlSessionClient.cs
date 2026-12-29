using System.Buffers;
using System.Diagnostics;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using VoxlClient.Core.Storage;
using VoxlClient.Core.Video;

namespace VoxlClient.Core.Protocol;

public sealed class VoxlSessionClient : IRemoteSessionClient
{
    private readonly record struct OutboundMessage(WebSocketMessageType Type, byte[] Payload);

    private readonly StripeDecoderManager _decoderManager = new();
    private readonly Channel<OutboundMessage> _sendChannel = Channel.CreateUnbounded<OutboundMessage>(
        new UnboundedChannelOptions { SingleReader = true, SingleWriter = false });

    private ClientWebSocket? _socket;
    private CancellationTokenSource? _cts;
    private CancellationTokenSource? _retryDelayCts;
    private Task? _runTask;
    private long _lastKeyframeRequestTicks;

    // Stats counters
    private long _statFrames;
    private long _statBytes;
    private double _statDecodeMs;
    private double _statPipeMs;
    private long _statDropped;
    private long _statWindowStartTicks;

    public StripeDecoderManager Decoder => _decoderManager;
    public DesktopProtocol Protocol => DesktopProtocol.Voxl;
    public bool IsConnected => _socket?.State == WebSocketState.Open;
    public int DesktopWidth { get; private set; }
    public int DesktopHeight { get; private set; }
    public int FrameWidth => _decoderManager.Width;
    public int FrameHeight => _decoderManager.Height;
    public string RemoteOs { get; private set; } = "linux";
    public bool RemoteIsMac => string.Equals(RemoteOs, "macos", StringComparison.OrdinalIgnoreCase);
    public bool IsReadOnly { get; private set; }
    public bool SupportsResize { get; private set; }
    public bool SupportsFiles => Files is not null;
    public double ResizeScale { get; private set; } = 1.0;
    public ResolvedVoxlEndpoint? ActiveEndpoint { get; private set; }
    public bool ActiveIgnoreTlsErrors { get; private set; }
    public FilesConfig? Files { get; private set; }

    public bool CopyFramebufferTo(IntPtr destPtr, int destStride, int destWidth, int destHeight)
        => _decoderManager.CopyFramebufferTo(destPtr, destStride, destWidth, destHeight);

    public event Action<string>? StatusChanged;
    public event Action<bool>? ConnectionStateChanged;
    public event Action<ServerMessageDto>? HelloReceived;
    public event Action? FrameReady;
    public event Action<CursorPacket>? CursorReceived;
    public event Action<string>? ClipboardTextReceived;
    public event Action<byte[]>? ClipboardImageReceived;
    public event Action<SessionStats>? StatsUpdated;

    static VoxlSessionClient()
    {
        if (OperatingSystem.IsMacOS())
        {
            // Avoid .NET 11.0 Network.framework SafeDeleteNwContext SIGABRT (dotnet/runtime#136439, #139655; fixed in .NET 12.0).
            AppContext.SetSwitch("System.Net.Security.UseNetworkFramework", false);
        }
    }

    public VoxlSessionClient()
    {
        _decoderManager.FrameCompleted += (frameId, decodeMs) =>
        {
            _statFrames++;
            _statDecodeMs += decodeMs;
            SendText(VoxlCommands.Ack(frameId));
            FrameReady?.Invoke();
        };
        _decoderManager.KeyframeNeeded += RequestKeyframeThrottled;
    }

    public Task StartAsync(ResolvedVoxlEndpoint endpoint, bool autoReconnect, bool ignoreTlsErrors = false)
        => StartAsync([endpoint], autoReconnect, ignoreTlsErrors);

    public Task StartAsync(IReadOnlyList<ResolvedVoxlEndpoint> candidates, bool autoReconnect, bool ignoreTlsErrors = false)
    {
        StopInternal();
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        _runTask = Task.Run(() => SessionLoopAsync(candidates, autoReconnect, ignoreTlsErrors, ct), ct);
        return Task.CompletedTask;
    }

    /// <summary>Cancels the current reconnect countdown wait and attempts to connect immediately.</summary>
    public void RetryNow()
    {
        try { _retryDelayCts?.Cancel(); } catch { }
    }

    public void SendText(string command)
    {
        if (!IsConnected)
            return;
        _sendChannel.Writer.TryWrite(new OutboundMessage(WebSocketMessageType.Text, Encoding.UTF8.GetBytes(command)));
    }

    public void SendBinary(byte typeByte, ReadOnlySpan<byte> payload)
    {
        if (!IsConnected)
            return;
        var buf = new byte[1 + payload.Length];
        buf[0] = typeByte;
        payload.CopyTo(buf.AsSpan(1));
        _sendChannel.Writer.TryWrite(new OutboundMessage(WebSocketMessageType.Binary, buf));
    }

    public void SendMouseMove(int x, int y) => SendText(VoxlCommands.Move(x, y));
    public void SendMouseButton(int x11Button, bool down) => SendText(VoxlCommands.Button(x11Button, down));
    public void SendScroll(double dx, double dy) => SendText(VoxlCommands.Scroll(dx, dy));
    public void SendKey(uint keysym, bool down) => SendText(VoxlCommands.Key(keysym, down));
    public void SendReleaseAll() => SendText(VoxlCommands.ReleaseAll);
    public void SendClipboardText(string text) => SendText(VoxlCommands.Clipboard(text));
    public void SendResize(int width, int height) => SendText(VoxlCommands.Resize(width, height));
    public void SendDisplay(int displayId) => SendText(VoxlCommands.Display(displayId));
    public void RequestKeyframe() => SendText(VoxlCommands.Keyframe);

    private void RequestKeyframeThrottled()
    {
        var now = Stopwatch.GetTimestamp();
        if (Stopwatch.GetElapsedTime(_lastKeyframeRequestTicks, now).TotalMilliseconds < 500)
            return;
        _lastKeyframeRequestTicks = now;
        SendText(VoxlCommands.Keyframe);
    }

    private async Task SessionLoopAsync(
        IReadOnlyList<ResolvedVoxlEndpoint> candidates,
        bool autoReconnect,
        bool ignoreTlsErrors,
        CancellationToken ct)
    {
        if (candidates.Count == 0)
            return;

        var activeIndex = 0;
        var hasEverConnected = false;
        var attempt = 0;
        while (!ct.IsCancellationRequested)
        {
            attempt++;
            var endpoint = candidates[activeIndex];
            using var ws = new ClientWebSocket();
            ws.Options.KeepAliveInterval = TimeSpan.FromSeconds(15);
            ws.Options.CollectHttpResponseDetails = true;
            if (!string.IsNullOrEmpty(endpoint.AuthorizationHeaderValue))
            {
                ws.Options.SetRequestHeader("Authorization", endpoint.AuthorizationHeaderValue);
            }

            using var handler = new SocketsHttpHandler
            {
                UseProxy = false,
                PooledConnectionLifetime = TimeSpan.FromMinutes(2)
            };
            if (ignoreTlsErrors)
            {
                handler.SslOptions.RemoteCertificateValidationCallback = static (_, _, _, _) => true;
            }
            using var invoker = new HttpMessageInvoker(handler);

            _socket = ws;
            var shouldFallbackImmediately = false;
            string? lastFailure = null;
            try
            {
                StatusChanged?.Invoke(attempt == 1
                    ? $"正在连接 {endpoint.WebSocketUri}…"
                    : $"正在重连 {endpoint.WebSocketUri}（第 {attempt} 次）…");
                using (var connectCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    connectCts.CancelAfter(TimeSpan.FromSeconds(10));
                    await ws.ConnectAsync(endpoint.WebSocketUri, invoker, connectCts.Token);
                }
                hasEverConnected = true;
                attempt = 0;
                ActiveEndpoint = endpoint;
                ActiveIgnoreTlsErrors = ignoreTlsErrors;

                ConnectionStateChanged?.Invoke(true);
                StatusChanged?.Invoke("已连接，等待远程桌面握手…");
                _statWindowStartTicks = Stopwatch.GetTimestamp();

                SendText(VoxlCommands.Video(true));
                SendText(VoxlCommands.Audio(false));

                using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                var sendTask = SendLoopAsync(ws, linkedCts.Token);
                var statsTask = StatsLoopAsync(linkedCts.Token);

                try
                {
                    await ReceiveLoopAsync(ws, linkedCts.Token);
                }
                finally
                {
                    linkedCts.Cancel();
                    try { await sendTask; } catch { }
                    try { await statsTask; } catch { }
                    // Give macOS Network.framework dispatch callbacks a brief chance to drain
                    // before disposing ws/handler (mitigates SafeDeleteNwContext race, dotnet/runtime#139655/#136439).
                    if (OperatingSystem.IsMacOS())
                        await Task.Delay(50);
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (OperationCanceledException)
            {
                lastFailure = "连接超时（10 秒未响应）";
                if (!hasEverConnected && activeIndex + 1 < candidates.Count)
                {
                    activeIndex++;
                    shouldFallbackImmediately = true;
                    StatusChanged?.Invoke($"连接超时，自动切换至 {candidates[activeIndex].WebSocketUri.Scheme}:// …");
                }
                else
                {
                    StatusChanged?.Invoke(lastFailure);
                }
            }
            catch (WebSocketException ex)
            {
                var deepest = ex.InnerException;
                while (deepest?.InnerException is not null)
                    deepest = deepest.InnerException;

                // If we haven't connected yet and have a fallback protocol (e.g. wss -> ws)
                // and server didn't respond with an HTTP auth error, try the next candidate immediately.
                if (!hasEverConnected && ws.HttpStatusCode == 0 && activeIndex + 1 < candidates.Count)
                {
                    activeIndex++;
                    shouldFallbackImmediately = true;
                    StatusChanged?.Invoke($"TLS 连接未响应，自动切换至 {candidates[activeIndex].WebSocketUri.Scheme}:// …");
                }
                else
                {
                    var detail = ws.HttpStatusCode == System.Net.HttpStatusCode.Unauthorized
                        ? "认证失败（401 Unauthorized）：请检查密码或 Token"
                        : ws.HttpStatusCode != 0
                            ? $"连接失败（HTTP {(int)ws.HttpStatusCode}）：{ex.Message}"
                            : deepest is not null
                                ? $"连接异常：{ex.Message} ({deepest.Message})"
                                : $"连接异常：{ex.Message}";
                    lastFailure = detail;
                    StatusChanged?.Invoke(detail);
                }
            }
            catch (Exception ex)
            {
                if (!hasEverConnected && activeIndex + 1 < candidates.Count)
                {
                    activeIndex++;
                    shouldFallbackImmediately = true;
                    StatusChanged?.Invoke($"自动切换至 {candidates[activeIndex].WebSocketUri.Scheme}:// …");
                }
                else
                {
                    lastFailure = $"连接异常：{ex.Message}";
                    StatusChanged?.Invoke(lastFailure);
                }
            }
            finally
            {
                _socket = null;
                Files = null;
                while (_sendChannel.Reader.TryRead(out _)) { }
                _decoderManager.Reset();
                ConnectionStateChanged?.Invoke(false);
            }

            if (shouldFallbackImmediately && !ct.IsCancellationRequested)
                continue;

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
                // User clicked Retry Now; continue loop immediately.
            }
            finally
            {
                _retryDelayCts = null;
            }
        }

        StatusChanged?.Invoke("未连接");
    }

    private async Task SendLoopAsync(ClientWebSocket ws, CancellationToken ct)
    {
        var reader = _sendChannel.Reader;
        while (await reader.WaitToReadAsync(ct))
        {
            while (reader.TryRead(out var msg))
            {
                if (ws.State != WebSocketState.Open)
                    return;
                await ws.SendAsync(msg.Payload, msg.Type, endOfMessage: true, ct);
            }
        }
    }

    private async Task ReceiveLoopAsync(ClientWebSocket ws, CancellationToken ct)
    {
        var rentBuffer = ArrayPool<byte>.Shared.Rent(256 * 1024);
        using var messageStream = new MemoryStream(256 * 1024);
        try
        {
            while (ws.State == WebSocketState.Open && !ct.IsCancellationRequested)
            {
                messageStream.SetLength(0);
                WebSocketReceiveResult result;
                do
                {
                    result = await ws.ReceiveAsync(rentBuffer, ct);
                    if (result.MessageType == WebSocketMessageType.Close)
                        return;
                    messageStream.Write(rentBuffer, 0, result.Count);
                } while (!result.EndOfMessage);

                var span = messageStream.GetBuffer().AsSpan(0, (int)messageStream.Length);
                if (result.MessageType == WebSocketMessageType.Text)
                {
                    if (!HandleTextMessage(span))
                        return;
                }
                else if (result.MessageType == WebSocketMessageType.Binary && span.Length > 0)
                {
                    HandleBinaryMessage(span);
                }
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(rentBuffer);
        }
    }

    private bool HandleTextMessage(ReadOnlySpan<byte> utf8)
    {
        ServerMessageDto? msg;
        try
        {
            msg = JsonSerializer.Deserialize(utf8, VoxlJsonContext.Default.ServerMessageDto);
        }
        catch
        {
            return true;
        }

        if (msg is null)
            return true;

        switch (msg.Type)
        {
            case "ping":
                SendText(VoxlCommands.Pong(msg.PingSent));
                break;

            case "close":
                // Return cleanly so SendLoopAsync and ReceiveLoopAsync finish before disposal,
                // avoiding concurrent CloseAsync + ReceiveAsync teardown on macOS Network.framework.
                return false;

            case "clip":
                if (msg.ClipboardText is not null)
                    ClipboardTextReceived?.Invoke(msg.ClipboardText);
                break;

            case "hello":
                DesktopWidth = msg.Width;
                DesktopHeight = msg.Height;
                RemoteOs = string.IsNullOrEmpty(msg.Os) ? "linux" : msg.Os;
                IsReadOnly = msg.ReadOnly == true;
                SupportsResize = msg.Resize is not null;
                ResizeScale = msg.Resize?.Scale ?? 1.0;
                Files = msg.Files;

                var stripes = msg.GetStripeLayouts();
                _decoderManager.Configure(msg.Width, msg.Height, stripes);
                StatusChanged?.Invoke($"已连接 · {msg.Width}×{msg.Height} ({RemoteOs})");
                HelloReceived?.Invoke(msg);
                RequestKeyframe();
                break;
        }

        return true;
    }

    private void HandleBinaryMessage(ReadOnlySpan<byte> data)
    {
        switch (data[0])
        {
            case VoxlBinType.Video:
                if (VideoHeader.TryParse(data, out var header))
                {
                    _statBytes += data.Length;
                    _statPipeMs += header.PipeMs;
                    _decoderManager.DecodeStripe(header, data[VideoHeader.Size..], out var dropped);
                    if (dropped)
                        _statDropped++;
                }
                break;

            case VoxlBinType.Cursor:
                if (CursorPacket.TryParse(data, out var cursor))
                    CursorReceived?.Invoke(cursor);
                break;

            case VoxlBinType.ClipImage:
                if (data.Length > 1)
                    ClipboardImageReceived?.Invoke(data[1..].ToArray());
                break;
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
            var decodeMs = _statDecodeMs;
            _statDecodeMs = 0;
            var pipeMs = _statPipeMs;
            _statPipeMs = 0;

            StatsUpdated?.Invoke(new SessionStats(
                Fps: frames / dt,
                Kbps: (bytes * 8.0) / 1000.0 / dt,
                DecodeMs: frames > 0 ? decodeMs / frames : 0,
                PipeMs: frames > 0 ? pipeMs / frames : 0,
                Stripes: _decoderManager.StripeCount,
                DroppedFrames: _statDropped,
                DecoderName: _decoderManager.DecoderName));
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

    public async ValueTask DisposeAsync()
    {
        await DisconnectAsync();
        _decoderManager.Dispose();
    }
}
