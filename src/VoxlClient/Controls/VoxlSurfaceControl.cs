using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using VoxlClient.Core.Protocol;

namespace VoxlClient.Controls;

/// <summary>
/// High-performance native Avalonia video surface for Voxl remote desktops.
/// Renders decoded BGRA32 frames directly via WriteableBitmap and forwards mouse,
/// smooth wheel, X11 Keysym keyboard, IME text, remote cursor, and dynamic resize events.
/// </summary>
public sealed class VoxlSurfaceControl : Control
{
    public static readonly StyledProperty<VoxlSessionClient?> SessionProperty =
        AvaloniaProperty.Register<VoxlSurfaceControl, VoxlSessionClient?>(nameof(Session));

    public static readonly StyledProperty<bool> AutoResizeProperty =
        AvaloniaProperty.Register<VoxlSurfaceControl, bool>(nameof(AutoResize), true);

    private VoxlSessionClient? _session;
    private WriteableBitmap? _bitmap;
    private int _bitmapWidth;
    private int _bitmapHeight;
    private int _framePending;
    private int _lastMouseX = -1;
    private int _lastMouseY = -1;
    private readonly Dictionary<Key, uint> _heldKeys = new();
    private CancellationTokenSource? _resizeDebounceCts;
    private WriteableBitmap? _cursorBitmap;

    public VoxlSessionClient? Session
    {
        get => GetValue(SessionProperty);
        set => SetValue(SessionProperty, value);
    }

    public bool AutoResize
    {
        get => GetValue(AutoResizeProperty);
        set => SetValue(AutoResizeProperty, value);
    }

    public event Func<Task<string?>>? LocalClipboardTextRequested;
    public event Func<Task<bool>>? LocalFilesPasteInterceptRequested;

    public bool TryMapPointToDesktop(Point point, out int deskX, out int deskY)
        => TryMapToDesktop(point, out deskX, out deskY);

    /// <summary>
    /// Captures the latest rendered remote desktop frame as a PNG thumbnail for the device card.
    /// </summary>
    public bool TrySaveThumbnail(string pngPath)
    {
        if (_bitmap is null || _bitmapWidth <= 0 || _bitmapHeight <= 0)
            return false;

        try
        {
            var dir = Path.GetDirectoryName(pngPath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);

            var tmp = pngPath + ".tmp";
            using (var fs = File.Create(tmp))
                _bitmap.Save(fs, new PngBitmapEncoderOptions());
            File.Move(tmp, pngPath, overwrite: true);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public VoxlSurfaceControl()
    {
        Focusable = true;
        ClipToBounds = true;
        RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.HighQuality);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == SessionProperty)
        {
            DetachSession(_session);
            _session = change.GetNewValue<VoxlSessionClient?>();
            AttachSession(_session);
        }
        else if (change.Property == BoundsProperty || change.Property == AutoResizeProperty)
        {
            ScheduleDynamicResize();
        }
    }

    private void AttachSession(VoxlSessionClient? session)
    {
        if (session is null)
            return;

        session.FrameReady += OnSessionFrameReady;
        session.CursorReceived += OnSessionCursorReceived;
        session.HelloReceived += OnSessionHelloReceived;
        session.ConnectionStateChanged += OnSessionConnectionChanged;
    }

    private void DetachSession(VoxlSessionClient? session)
    {
        if (session is null)
            return;

        session.FrameReady -= OnSessionFrameReady;
        session.CursorReceived -= OnSessionCursorReceived;
        session.HelloReceived -= OnSessionHelloReceived;
        session.ConnectionStateChanged -= OnSessionConnectionChanged;
    }

    private void OnSessionHelloReceived(ServerMessageDto hello)
    {
        Dispatcher.UIThread.Post(() =>
        {
            RequestDynamicResize(immediate: true);
            InvalidateVisual();
        });
    }

    private void OnSessionConnectionChanged(bool connected)
    {
        if (!connected)
        {
            Dispatcher.UIThread.Post(() =>
            {
                _heldKeys.Clear();
                Cursor = Cursor.Default;
                InvalidateVisual();
            });
        }
    }

    private void OnSessionFrameReady()
    {
        if (Interlocked.Exchange(ref _framePending, 1) == 0)
        {
            Dispatcher.UIThread.Post(PresentFrame, DispatcherPriority.Render);
        }
    }

    private void PresentFrame()
    {
        Interlocked.Exchange(ref _framePending, 0);
        var session = _session;
        if (session is null)
            return;

        var w = session.Decoder.Width;
        var h = session.Decoder.Height;
        if (w <= 0 || h <= 0)
            return;

        if (_bitmap is null || _bitmapWidth != w || _bitmapHeight != h)
        {
            _bitmap?.Dispose();
            _bitmap = new WriteableBitmap(
                new PixelSize(w, h),
                new Vector(96, 96),
                PixelFormat.Bgra8888,
                AlphaFormat.Opaque);
            _bitmapWidth = w;
            _bitmapHeight = h;
        }

        using (var locked = _bitmap.Lock())
        {
            session.Decoder.CopyFramebufferTo(locked.Address, locked.RowBytes, w, h);
        }

        InvalidateVisual();
    }

    private void OnSessionCursorReceived(CursorPacket packet)
    {
        Dispatcher.UIThread.Post(() => ApplyRemoteCursor(packet), DispatcherPriority.Background);
    }

    private unsafe void ApplyRemoteCursor(CursorPacket packet)
    {
        if (packet.Width == 0 || packet.Height == 0 || packet.RgbaPixels.Length == 0)
        {
            Cursor = new Cursor(StandardCursorType.None);
            return;
        }

        try
        {
            // Scale remote cursor to natural logical pointer size (typically 18–26 logical px)
            // matching the on-screen desktop scale, preventing oversized cursors on Retina displays.
            var dest = ComputeDestinationRect();
            var viewScale = (_bitmapWidth > 0 && dest.Width > 0)
                ? dest.Width / _bitmapWidth
                : 1.0;

            var maxDim = Math.Max((int)packet.Width, (int)packet.Height);
            var targetScale = Math.Clamp(viewScale, 18.0 / maxDim, 26.0 / maxDim);
            // Never upscale small cursors beyond 1x
            if (maxDim <= 24)
                targetScale = Math.Min(targetScale, 1.0);

            var dstW = Math.Max(1, (int)Math.Round(packet.Width * targetScale));
            var dstH = Math.Max(1, (int)Math.Round(packet.Height * targetScale));

            _cursorBitmap?.Dispose();
            _cursorBitmap = new WriteableBitmap(
                new PixelSize(dstW, dstH),
                new Vector(96, 96),
                PixelFormat.Bgra8888,
                AlphaFormat.Unpremul);

            using (var fb = _cursorBitmap.Lock())
            {
                var dst = (byte*)fb.Address;
                var src = packet.RgbaPixels;
                var srcW = (int)packet.Width;
                var srcH = (int)packet.Height;

                for (var y = 0; y < dstH; y++)
                {
                    var dstRow = dst + y * fb.RowBytes;
                    var fy = (y + 0.5) * srcH / dstH - 0.5;
                    var y0 = Math.Clamp((int)Math.Floor(fy), 0, srcH - 1);
                    var y1 = Math.Clamp(y0 + 1, 0, srcH - 1);
                    var wy = Math.Clamp(fy - y0, 0.0, 1.0);

                    for (var x = 0; x < dstW; x++)
                    {
                        var fx = (x + 0.5) * srcW / dstW - 0.5;
                        var x0 = Math.Clamp((int)Math.Floor(fx), 0, srcW - 1);
                        var x1 = Math.Clamp(x0 + 1, 0, srcW - 1);
                        var wx = Math.Clamp(fx - x0, 0.0, 1.0);

                        var i00 = (y0 * srcW + x0) * 4;
                        var i10 = (y0 * srcW + x1) * 4;
                        var i01 = (y1 * srcW + x0) * 4;
                        var i11 = (y1 * srcW + x1) * 4;

                        var w00 = (1.0 - wx) * (1.0 - wy);
                        var w10 = wx * (1.0 - wy);
                        var w01 = (1.0 - wx) * wy;
                        var w11 = wx * wy;

                        var r = (byte)Math.Clamp(src[i00 + 0] * w00 + src[i10 + 0] * w10 + src[i01 + 0] * w01 + src[i11 + 0] * w11, 0, 255);
                        var g = (byte)Math.Clamp(src[i00 + 1] * w00 + src[i10 + 1] * w10 + src[i01 + 1] * w01 + src[i11 + 1] * w11, 0, 255);
                        var b = (byte)Math.Clamp(src[i00 + 2] * w00 + src[i10 + 2] * w10 + src[i01 + 2] * w01 + src[i11 + 2] * w11, 0, 255);
                        var a = (byte)Math.Clamp(src[i00 + 3] * w00 + src[i10 + 3] * w10 + src[i01 + 3] * w01 + src[i11 + 3] * w11, 0, 255);

                        var di = x * 4;
                        dstRow[di + 0] = b;
                        dstRow[di + 1] = g;
                        dstRow[di + 2] = r;
                        dstRow[di + 3] = a;
                    }
                }
            }

            var hotX = Math.Clamp((int)Math.Round(packet.HotX * targetScale), 0, Math.Max(0, dstW - 1));
            var hotY = Math.Clamp((int)Math.Round(packet.HotY * targetScale), 0, Math.Max(0, dstH - 1));
            Cursor = new Cursor(_cursorBitmap, new PixelPoint(hotX, hotY));
        }
        catch
        {
            Cursor = Cursor.Default;
        }
    }

    private Rect ComputeDestinationRect()
    {
        var bounds = new Rect(Bounds.Size);
        if (_bitmap is null || _bitmapWidth <= 0 || _bitmapHeight <= 0 || bounds.Width <= 0 || bounds.Height <= 0)
            return bounds;

        var scale = Math.Min(bounds.Width / _bitmapWidth, bounds.Height / _bitmapHeight);
        var drawW = _bitmapWidth * scale;
        var drawH = _bitmapHeight * scale;
        var x = (bounds.Width - drawW) * 0.5;
        var y = (bounds.Height - drawH) * 0.5;
        return new Rect(x, y, drawW, drawH);
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        context.FillRectangle(Brushes.Black, new Rect(Bounds.Size));

        if (_bitmap is not null && _bitmapWidth > 0 && _bitmapHeight > 0)
        {
            var destRect = ComputeDestinationRect();
            context.DrawImage(_bitmap, new Rect(0, 0, _bitmapWidth, _bitmapHeight), destRect);
        }
    }

    private bool TryMapToDesktop(Point point, out int deskX, out int deskY)
    {
        deskX = 0;
        deskY = 0;
        var session = _session;
        if (session is null || session.DesktopWidth <= 0 || session.DesktopHeight <= 0)
            return false;

        var dest = ComputeDestinationRect();
        if (dest.Width <= 0 || dest.Height <= 0)
            return false;

        var nx = (point.X - dest.X) / dest.Width;
        var ny = (point.Y - dest.Y) / dest.Height;
        deskX = Math.Clamp((int)Math.Round(nx * session.DesktopWidth), 0, session.DesktopWidth - 1);
        deskY = Math.Clamp((int)Math.Round(ny * session.DesktopHeight), 0, session.DesktopHeight - 1);
        return true;
    }

    private void SendPointerMove(Point pos, bool force = false)
    {
        var session = _session;
        if (session is null || !session.IsConnected || session.IsReadOnly)
            return;

        if (!TryMapToDesktop(pos, out var x, out var y))
            return;

        if (force || x != _lastMouseX || y != _lastMouseY)
        {
            _lastMouseX = x;
            _lastMouseY = y;
            session.SendMouseMove(x, y);
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        SendPointerMove(e.GetPosition(this));
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();
        var session = _session;
        if (session is null || !session.IsConnected || session.IsReadOnly)
            return;

        SendPointerMove(e.GetPosition(this), force: true);
        var button = MapMouseButton(e.GetCurrentPoint(this).Properties.PointerUpdateKind);
        if (button != 0)
        {
            session.SendMouseButton(button, down: true);
            e.Handled = true;
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        var session = _session;
        if (session is null || !session.IsConnected || session.IsReadOnly)
            return;

        SendPointerMove(e.GetPosition(this), force: true);
        var button = MapMouseButton(e.GetCurrentPoint(this).Properties.PointerUpdateKind);
        if (button != 0)
        {
            session.SendMouseButton(button, down: false);
            e.Handled = true;
        }
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        var session = _session;
        if (session is null || !session.IsConnected || session.IsReadOnly)
            return;

        SendPointerMove(e.GetPosition(this));
        var dest = ComputeDestinationRect();
        var deskPerPx = dest.Width > 0 && session.DesktopWidth > 0
            ? session.DesktopWidth / dest.Width
            : 1.0;

        // Avalonia WheelDelta: positive Y is scroll up; Voxl expects browser WheelEvent deltaY (positive = down)
        var dx = -e.Delta.X * 60.0 * deskPerPx;
        var dy = -e.Delta.Y * 60.0 * deskPerPx;
        if (Math.Abs(dx) >= 0.5 || Math.Abs(dy) >= 0.5)
        {
            session.SendScroll(dx, dy);
            e.Handled = true;
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var session = _session;
        if (session is null || !session.IsConnected || session.IsReadOnly)
            return;

        var localIsMac = OperatingSystem.IsMacOS();
        var shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        var keysym = X11KeysymMapper.FromKeyName(e.Key.ToString(), shift, localIsMac, session.RemoteIsMac);
        if (keysym == 0)
            return;

        // Sync local clipboard to remote right before Cmd+V / Ctrl+V
        var accel = localIsMac
            ? e.KeyModifiers.HasFlag(KeyModifiers.Meta)
            : e.KeyModifiers.HasFlag(KeyModifiers.Control);

        if (accel && e.Key == Key.V && (LocalClipboardTextRequested is not null || LocalFilesPasteInterceptRequested is not null))
        {
            _ = SyncClipboardAndPasteAsync(session, keysym, localIsMac && e.KeyModifiers.HasFlag(KeyModifiers.Meta));
            e.Handled = true;
            return;
        }

        // macOS swallows keyup for keys released while Command is held: send as tap
        var isModifierKey = e.Key is Key.LeftShift or Key.RightShift or Key.LeftCtrl or Key.RightCtrl
            or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin or Key.CapsLock;
        if (localIsMac && e.KeyModifiers.HasFlag(KeyModifiers.Meta) && !isModifierKey)
        {
            session.SendKey(keysym, down: true);
            session.SendKey(keysym, down: false);
            e.Handled = true;
            return;
        }

        _heldKeys[e.Key] = keysym;
        session.SendKey(keysym, down: true);
        e.Handled = true;
    }

    private async Task SyncClipboardAndPasteAsync(VoxlSessionClient session, uint vKeysym, bool tapOnly)
    {
        try
        {
            if (LocalFilesPasteInterceptRequested is not null && await LocalFilesPasteInterceptRequested.Invoke())
                return;

            if (LocalClipboardTextRequested is not null)
            {
                var text = await LocalClipboardTextRequested.Invoke();
                if (!string.IsNullOrEmpty(text))
                {
                    session.SendClipboardText(text);
                    await Task.Delay(25);
                }
            }
        }
        catch
        {
        }

        session.SendKey(vKeysym, down: true);
        if (tapOnly)
            session.SendKey(vKeysym, down: false);
        else
            _heldKeys[Key.V] = vKeysym;
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        var session = _session;
        if (session is null || !session.IsConnected || session.IsReadOnly)
            return;

        if (_heldKeys.Remove(e.Key, out var keysym))
        {
            session.SendKey(keysym, down: false);
            e.Handled = true;
        }
    }

    protected override void OnTextInput(TextInputEventArgs e)
    {
        base.OnTextInput(e);
        var session = _session;
        if (session is null || !session.IsConnected || session.IsReadOnly || string.IsNullOrEmpty(e.Text))
            return;

        // Only forward non-ASCII / IME composed text here (ASCII keys are handled in OnKeyDown)
        var hasNonAscii = false;
        foreach (var ch in e.Text)
        {
            if (ch > 0x7E)
            {
                hasNonAscii = true;
                break;
            }
        }

        if (!hasNonAscii)
            return;

        foreach (var ks in X11KeysymMapper.EnumerateTextKeysyms(e.Text))
        {
            session.SendKey(ks, down: true);
            session.SendKey(ks, down: false);
        }

        e.Handled = true;
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        _heldKeys.Clear();
        _session?.SendReleaseAll();
    }

    public void RequestDynamicResize(bool immediate = false)
        => ScheduleDynamicResize(immediate);

    private void ScheduleDynamicResize(bool immediate = false)
    {
        var session = _session;
        if (!AutoResize || session is null || !session.IsConnected || !session.SupportsResize)
            return;

        var w = (int)Math.Round(Bounds.Width * session.ResizeScale);
        var h = (int)Math.Round(Bounds.Height * session.ResizeScale);
        // Align to even pixels for H.264 YUV420
        w &= ~1;
        h &= ~1;
        if (w < 320 || h < 240)
            return;

        _resizeDebounceCts?.Cancel();
        _resizeDebounceCts?.Dispose();
        if (immediate)
        {
            _resizeDebounceCts = null;
            if (w != session.DesktopWidth || h != session.DesktopHeight)
                session.SendResize(w, h);
            return;
        }

        var cts = new CancellationTokenSource();
        _resizeDebounceCts = cts;

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(100, cts.Token);
                if (session.IsConnected && (w != session.DesktopWidth || h != session.DesktopHeight))
                {
                    session.SendResize(w, h);
                }
            }
            catch (OperationCanceledException)
            {
            }
        }, cts.Token);
    }

    private static int MapMouseButton(PointerUpdateKind kind) => kind switch
    {
        PointerUpdateKind.LeftButtonPressed or PointerUpdateKind.LeftButtonReleased => 1,
        PointerUpdateKind.MiddleButtonPressed or PointerUpdateKind.MiddleButtonReleased => 2,
        PointerUpdateKind.RightButtonPressed or PointerUpdateKind.RightButtonReleased => 3,
        PointerUpdateKind.XButton1Pressed or PointerUpdateKind.XButton1Released => 8,
        PointerUpdateKind.XButton2Pressed or PointerUpdateKind.XButton2Released => 9,
        _ => 0
    };
}
