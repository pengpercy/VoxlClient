using VoxlClient.Core.Storage;

namespace VoxlClient.Core.Protocol;

/// <summary>
/// Common in-window remote desktop session contract implemented by Voxl (H.264/WebSocket),
/// VNC (built-in pure C# RFB 3.3/3.8), and RDP (FreeRDP native library loader).
/// </summary>
public interface IRemoteSessionClient : IAsyncDisposable
{
    DesktopProtocol Protocol { get; }
    bool IsConnected { get; }
    int DesktopWidth { get; }
    int DesktopHeight { get; }
    int FrameWidth { get; }
    int FrameHeight { get; }
    string RemoteOs { get; }
    bool RemoteIsMac { get; }
    bool IsReadOnly { get; }
    bool SupportsResize { get; }
    bool SupportsFiles { get; }
    double ResizeScale { get; }
    FilesConfig? Files { get; }

    event Action<string>? StatusChanged;
    event Action<bool>? ConnectionStateChanged;
    event Action<ServerMessageDto>? HelloReceived;
    event Action? FrameReady;
    event Action<CursorPacket>? CursorReceived;
    event Action<string>? ClipboardTextReceived;
    event Action<SessionStats>? StatsUpdated;

    bool CopyFramebufferTo(IntPtr destPtr, int destStride, int destWidth, int destHeight);
    void RetryNow();
    void SendMouseMove(int x, int y);
    void SendMouseButton(int x11Button, bool down);
    void SendScroll(double dx, double dy);
    void SendKey(uint keysym, bool down);
    void SendReleaseAll();
    void SendClipboardText(string text);
    void SendResize(int width, int height);
    void SendDisplay(int displayId);
    void RequestKeyframe();
    Task DisconnectAsync();
}
