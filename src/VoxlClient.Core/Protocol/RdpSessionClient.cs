using System.Diagnostics;
using System.Runtime.InteropServices;
using VoxlClient.Core.Storage;

namespace VoxlClient.Core.Protocol;

/// <summary>
/// In-window RDP session client backed by the ABI-stable native shim libvoxl_freerdp
/// (linked against FreeRDP 3 + WinPR 3). Zero compile-time native dependency; 100% NativeAOT-compatible.
/// </summary>
public sealed class RdpSessionClient : IRemoteSessionClient
{
    private const ushort PTR_FLAGS_MOVE = 0x0800;
    private const ushort PTR_FLAGS_DOWN = 0x8000;
    private const ushort PTR_FLAGS_BUTTON1 = 0x1000;
    private const ushort PTR_FLAGS_BUTTON2 = 0x2000;
    private const ushort PTR_FLAGS_BUTTON3 = 0x4000;
    private const ushort PTR_FLAGS_WHEEL = 0x0200;
    private const ushort PTR_FLAGS_WHEEL_NEGATIVE = 0x0100;

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void FrameCallback(IntPtr userdata, int width, int height);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void StatusCallback(IntPtr userdata, IntPtr statusUtf8);

    private sealed unsafe class ShimApi
    {
        public IntPtr Handle;
        public string LibraryName = "";
        public delegate* unmanaged[Cdecl]<byte*, uint, byte*, byte*, byte*, uint, uint, int, IntPtr, IntPtr, IntPtr, IntPtr> Create;
        public delegate* unmanaged[Cdecl]<IntPtr, int> Connect;
        public delegate* unmanaged[Cdecl]<IntPtr, uint, int> Poll;
        public delegate* unmanaged[Cdecl]<IntPtr, IntPtr, int, int, int, int> CopyFrame;
        public delegate* unmanaged[Cdecl]<IntPtr, int*, int*, void> GetSize;
        public delegate* unmanaged[Cdecl]<IntPtr, uint> LastError;
        public delegate* unmanaged[Cdecl]<IntPtr, ushort, ushort, ushort, void> Mouse;
        public delegate* unmanaged[Cdecl]<IntPtr, ushort, int, void> UnicodeKey;
        public delegate* unmanaged[Cdecl]<IntPtr, uint, int, void> ScancodeKey;
        public delegate* unmanaged[Cdecl]<IntPtr, void> Disconnect;
        public delegate* unmanaged[Cdecl]<IntPtr, void> Destroy;
    }

    private static readonly Lazy<ShimApi?> CachedApi = new(TryLoadApi);

    public static bool IsBackendAvailable => CachedApi.Value is not null;

    public static string DescribeBackend()
        => CachedApi.Value is { } api
            ? $"FreeRDP 3 ({api.LibraryName})"
            : "FreeRDP 3 (未检测到 voxl_freerdp)";

    private static unsafe ShimApi? TryLoadApi()
    {
        var baseDir = AppContext.BaseDirectory;
        string[] candidates = OperatingSystem.IsWindows()
            ? [
                Path.Combine(baseDir, "voxl_freerdp.dll"),
                "voxl_freerdp.dll"
            ]
            : OperatingSystem.IsMacOS()
                ? [
                    Path.Combine(baseDir, "libvoxl_freerdp.dylib"),
                    "libvoxl_freerdp.dylib"
                ]
                : [
                    Path.Combine(baseDir, "libvoxl_freerdp.so"),
                    "libvoxl_freerdp.so"
                ];

        foreach (var path in candidates)
        {
            if (!NativeLibrary.TryLoad(path, out var lib))
                continue;

            if (NativeLibrary.TryGetExport(lib, "voxl_rdp_create", out var pCreate) &&
                NativeLibrary.TryGetExport(lib, "voxl_rdp_connect", out var pConnect) &&
                NativeLibrary.TryGetExport(lib, "voxl_rdp_poll", out var pPoll) &&
                NativeLibrary.TryGetExport(lib, "voxl_rdp_copy_frame", out var pCopy) &&
                NativeLibrary.TryGetExport(lib, "voxl_rdp_get_size", out var pSize) &&
                NativeLibrary.TryGetExport(lib, "voxl_rdp_last_error", out var pErr) &&
                NativeLibrary.TryGetExport(lib, "voxl_rdp_mouse", out var pMouse) &&
                NativeLibrary.TryGetExport(lib, "voxl_rdp_unicode_key", out var pUniKey) &&
                NativeLibrary.TryGetExport(lib, "voxl_rdp_scancode_key", out var pScanKey) &&
                NativeLibrary.TryGetExport(lib, "voxl_rdp_disconnect", out var pDisconnect) &&
                NativeLibrary.TryGetExport(lib, "voxl_rdp_destroy", out var pDestroy))
            {
                return new ShimApi
                {
                    Handle = lib,
                    LibraryName = Path.GetFileName(path),
                    Create = (delegate* unmanaged[Cdecl]<byte*, uint, byte*, byte*, byte*, uint, uint, int, IntPtr, IntPtr, IntPtr, IntPtr>)pCreate,
                    Connect = (delegate* unmanaged[Cdecl]<IntPtr, int>)pConnect,
                    Poll = (delegate* unmanaged[Cdecl]<IntPtr, uint, int>)pPoll,
                    CopyFrame = (delegate* unmanaged[Cdecl]<IntPtr, IntPtr, int, int, int, int>)pCopy,
                    GetSize = (delegate* unmanaged[Cdecl]<IntPtr, int*, int*, void>)pSize,
                    LastError = (delegate* unmanaged[Cdecl]<IntPtr, uint>)pErr,
                    Mouse = (delegate* unmanaged[Cdecl]<IntPtr, ushort, ushort, ushort, void>)pMouse,
                    UnicodeKey = (delegate* unmanaged[Cdecl]<IntPtr, ushort, int, void>)pUniKey,
                    ScancodeKey = (delegate* unmanaged[Cdecl]<IntPtr, uint, int, void>)pScanKey,
                    Disconnect = (delegate* unmanaged[Cdecl]<IntPtr, void>)pDisconnect,
                    Destroy = (delegate* unmanaged[Cdecl]<IntPtr, void>)pDestroy
                };
            }

            NativeLibrary.Free(lib);
        }

        return null;
    }

    private IntPtr _handle;
    private readonly object _handleLock = new();
    private CancellationTokenSource? _cts;
    private CancellationTokenSource? _retryDelayCts;
    private Task? _runTask;
    private FrameCallback? _frameCb;
    private StatusCallback? _statusCb;
    private volatile bool _connected;
    private int _desktopWidth;
    private int _desktopHeight;
    private int _lastX;
    private int _lastY;
    private long _statFrames;
    private long _statWindowStartTicks;

    public DesktopProtocol Protocol => DesktopProtocol.Rdp;
    public bool IsConnected => _connected;
    public int DesktopWidth => _desktopWidth;
    public int DesktopHeight => _desktopHeight;
    public int FrameWidth => _desktopWidth;
    public int FrameHeight => _desktopHeight;
    public string RemoteOs => "windows";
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
    public event Action<string>? ClipboardTextReceived { add { } remove { } }
    public event Action<SessionStats>? StatsUpdated;

    public Task StartAsync(
        ResolvedTcpEndpoint endpoint,
        string username,
        string password,
        string domain,
        bool ignoreTlsErrors,
        bool autoReconnect)
    {
        StopInternal();
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        _runTask = Task.Run(() => SessionLoopAsync(endpoint, username, password, domain, ignoreTlsErrors, autoReconnect, ct), ct);
        return Task.CompletedTask;
    }

    public void RetryNow()
    {
        try { _retryDelayCts?.Cancel(); } catch { }
    }

    public unsafe bool CopyFramebufferTo(IntPtr destPtr, int destStride, int destWidth, int destHeight)
    {
        var api = CachedApi.Value;
        if (api is null) return false;
        lock (_handleLock)
        {
            if (_handle == IntPtr.Zero) return false;
            return api.CopyFrame(_handle, destPtr, destStride, destWidth, destHeight) != 0;
        }
    }

    public unsafe void SendMouseMove(int x, int y)
    {
        _lastX = Math.Clamp(x, 0, 65535);
        _lastY = Math.Clamp(y, 0, 65535);
        var api = CachedApi.Value;
        if (api is null || !_connected) return;
        lock (_handleLock)
        {
            if (_handle != IntPtr.Zero)
                api.Mouse(_handle, PTR_FLAGS_MOVE, (ushort)_lastX, (ushort)_lastY);
        }
    }

    public unsafe void SendMouseButton(int x11Button, bool down)
    {
        ushort btn = x11Button switch
        {
            1 => PTR_FLAGS_BUTTON1,
            2 => PTR_FLAGS_BUTTON3, // Middle
            3 => PTR_FLAGS_BUTTON2, // Right
            _ => 0
        };
        if (btn == 0) return;
        ushort flags = (ushort)(btn | (down ? PTR_FLAGS_DOWN : 0));
        var api = CachedApi.Value;
        if (api is null || !_connected) return;
        lock (_handleLock)
        {
            if (_handle != IntPtr.Zero)
                api.Mouse(_handle, flags, (ushort)_lastX, (ushort)_lastY);
        }
    }

    public unsafe void SendScroll(double dx, double dy)
    {
        if (Math.Abs(dy) < 0.01) return;
        var api = CachedApi.Value;
        if (api is null || !_connected) return;
        int amount = Math.Clamp((int)Math.Round(Math.Abs(dy) * 120), 1, 255);
        ushort flags = (ushort)(PTR_FLAGS_WHEEL | (dy < 0 ? PTR_FLAGS_WHEEL_NEGATIVE : 0) | amount);
        lock (_handleLock)
        {
            if (_handle != IntPtr.Zero)
                api.Mouse(_handle, flags, (ushort)_lastX, (ushort)_lastY);
        }
    }

    public unsafe void SendKey(uint keysym, bool down)
    {
        var api = CachedApi.Value;
        if (api is null || !_connected) return;
        // Printable Latin-1 / Unicode keysym -> Unicode keyboard event
        if (keysym is >= 0x20 and <= 0x7E)
        {
            lock (_handleLock)
            {
                if (_handle != IntPtr.Zero)
                    api.UnicodeKey(_handle, (ushort)keysym, down ? 1 : 0);
            }
            return;
        }
        if ((keysym & 0xFF000000) == 0x01000000)
        {
            lock (_handleLock)
            {
                if (_handle != IntPtr.Zero)
                    api.UnicodeKey(_handle, (ushort)(keysym & 0xFFFF), down ? 1 : 0);
            }
            return;
        }

        uint rdpScan = KeysymToRdpScancode(keysym);
        if (rdpScan == 0) return;
        lock (_handleLock)
        {
            if (_handle != IntPtr.Zero)
                api.ScancodeKey(_handle, rdpScan, down ? 1 : 0);
        }
    }

    public void SendReleaseAll() { }
    public void SendClipboardText(string text) { }
    public void SendResize(int width, int height) { }
    public void SendDisplay(int displayId) { }
    public void RequestKeyframe() => FrameReady?.Invoke();

    private static uint KeysymToRdpScancode(uint keysym) => keysym switch
    {
        0xFF08 => 0x000E, // BackSpace
        0xFF09 => 0x000F, // Tab
        0xFF0D => 0x001C, // Return
        0xFF1B => 0x0001, // Escape
        0xFF50 => 0xE047, // Home
        0xFF51 => 0xE04B, // Left
        0xFF52 => 0xE048, // Up
        0xFF53 => 0xE04D, // Right
        0xFF54 => 0xE050, // Down
        0xFF55 => 0xE049, // Page_Up
        0xFF56 => 0xE051, // Page_Down
        0xFF57 => 0xE04F, // End
        0xFFFF => 0xE053, // Delete
        0xFFE1 => 0x002A, // Shift_L
        0xFFE2 => 0x0036, // Shift_R
        0xFFE3 => 0x001D, // Control_L
        0xFFE4 => 0xE01D, // Control_R
        0xFFE9 => 0x0038, // Alt_L
        0xFFEA => 0xE038, // Alt_R
        0xFFEB => 0xE05B, // Super_L
        0xFFEC => 0xE05C, // Super_R
        >= 0xFFBE and <= 0xFFC7 => 0x003Bu + (keysym - 0xFFBE), // F1..F10
        0xFFC8 => 0x0057, // F11
        0xFFC9 => 0x0058, // F12
        _ => 0
    };

    private static unsafe IntPtr NativeCreate(
        ShimApi api,
        string host, uint port,
        string user, string pass, string domain,
        uint w, uint h, bool ignoreCert,
        IntPtr frameCbPtr, IntPtr statusCbPtr)
    {
        var hBytes = System.Text.Encoding.UTF8.GetBytes(host + "\0");
        var uBytes = System.Text.Encoding.UTF8.GetBytes(user + "\0");
        var pBytes = System.Text.Encoding.UTF8.GetBytes(pass + "\0");
        var dBytes = System.Text.Encoding.UTF8.GetBytes(domain + "\0");
        fixed (byte* pH = hBytes, pU = uBytes, pP = pBytes, pD = dBytes)
        {
            return api.Create(pH, port, pU, pP, pD, w, h, ignoreCert ? 1 : 0, frameCbPtr, statusCbPtr, IntPtr.Zero);
        }
    }

    private static unsafe int NativeConnect(ShimApi api, IntPtr handle) => api.Connect(handle);
    private static unsafe int NativePoll(ShimApi api, IntPtr handle, uint timeoutMs) => api.Poll(handle, timeoutMs);
    private static unsafe uint NativeLastError(ShimApi api, IntPtr handle) => api.LastError(handle);
    private static unsafe void NativeDestroy(ShimApi api, IntPtr handle)
    {
        try { api.Disconnect(handle); } catch { }
        try { api.Destroy(handle); } catch { }
    }

    private async Task SessionLoopAsync(
        ResolvedTcpEndpoint endpoint,
        string username,
        string password,
        string domain,
        bool ignoreTlsErrors,
        bool autoReconnect,
        CancellationToken ct)
    {
        var api = CachedApi.Value;
        if (api is null)
        {
            StatusChanged?.Invoke(
                "未检测到 FreeRDP 内嵌组件（libvoxl_freerdp）。" +
                "请使用包含 FreeRDP 3 的正式构建版本，或将 libvoxl_freerdp 放到程序目录后重试。");
            ConnectionStateChanged?.Invoke(false);
            return;
        }

        _frameCb = (_, w, h) =>
        {
            _desktopWidth = w;
            _desktopHeight = h;
            Interlocked.Increment(ref _statFrames);
            FrameReady?.Invoke();
        };
        _statusCb = (_, ptr) =>
        {
            var s = Marshal.PtrToStringUTF8(ptr);
            if (!string.IsNullOrEmpty(s))
                StatusChanged?.Invoke(s);
        };

        var frameCbPtr = Marshal.GetFunctionPointerForDelegate(_frameCb);
        var statusCbPtr = Marshal.GetFunctionPointerForDelegate(_statusCb);

        var attempt = 0;
        while (!ct.IsCancellationRequested)
        {
            attempt++;
            string? lastFailure = null;
            IntPtr h = IntPtr.Zero;
            try
            {
                StatusChanged?.Invoke(attempt == 1
                    ? $"正在通过 {api.LibraryName} 连接 {endpoint.DisplayUri}…"
                    : $"正在重连 {endpoint.DisplayUri}（第 {attempt} 次）…");

                h = NativeCreate(api, endpoint.Host, (uint)endpoint.Port, username, password, domain, 1280, 800, ignoreTlsErrors, frameCbPtr, statusCbPtr);
                if (h == IntPtr.Zero)
                    throw new InvalidOperationException("FreeRDP 初始化上下文失败。");

                lock (_handleLock) { _handle = h; }

                if (NativeConnect(api, h) == 0)
                {
                    var err = NativeLastError(api, h);
                    throw new InvalidOperationException($"FreeRDP 连接失败（错误码 0x{err:X8}）。");
                }

                _connected = true;
                attempt = 0;
                _statWindowStartTicks = Stopwatch.GetTimestamp();
                ConnectionStateChanged?.Invoke(true);
                StatusChanged?.Invoke($"已连接 · {endpoint.DisplayUri} (RDP)");
                HelloReceived?.Invoke(new ServerMessageDto
                {
                    Type = "hello",
                    Width = Math.Max(1, _desktopWidth > 0 ? _desktopWidth : 1280),
                    Height = Math.Max(1, _desktopHeight > 0 ? _desktopHeight : 800),
                    Os = "windows"
                });

                using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                var statsTask = StatsLoopAsync(linkedCts.Token);
                try
                {
                    while (!ct.IsCancellationRequested)
                    {
                        var rc = NativePoll(api, h, 30);
                        if (rc <= 0)
                            break;
                    }
                }
                finally
                {
                    linkedCts.Cancel();
                    try { await statsTask; } catch { }
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                lastFailure = $"RDP 连接异常：{ex.Message}";
                StatusChanged?.Invoke(lastFailure);
            }
            finally
            {
                _connected = false;
                IntPtr toDestroy;
                lock (_handleLock)
                {
                    toDestroy = _handle;
                    _handle = IntPtr.Zero;
                }
                if (toDestroy != IntPtr.Zero)
                    NativeDestroy(api, toDestroy);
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

    private async Task StatsLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            await Task.Delay(1000, ct);
            var now = Stopwatch.GetTimestamp();
            var dt = Math.Max(0.001, Stopwatch.GetElapsedTime(_statWindowStartTicks, now).TotalSeconds);
            _statWindowStartTicks = now;
            var frames = Interlocked.Exchange(ref _statFrames, 0);
            StatsUpdated?.Invoke(new SessionStats(
                Fps: frames / dt,
                Kbps: 0,
                DecodeMs: 0,
                PipeMs: 0,
                Stripes: 1,
                DroppedFrames: 0,
                DecoderName: "FreeRDP 3"));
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
