using AwAUI.Graphics;
using AwAUI.Themes.Fluent;
using VoxlClient.Helpers;
using AwAUI.Imaging;
using VoxlClient.Core.Protocol;
using VoxlClient.ViewModels;
using Path = System.IO.Path;

namespace VoxlClient.Views;

internal sealed partial class SessionPage(SessionWindowViewModel vm, Window window, Window main)
    : Page(vm.Localization, vm)
{
    private readonly Ref<Element> _screen = new();
    private readonly Ref<Element> _picture = new();
    private readonly CancellationTokenSource _closed = new();
    private Bitmap? _frame;
    private ImageSource? _image;
    private int _pending;
    private int _resizeId;
    private Size _size;
    private const int IdleDelayMs = 4000;
    private const int RevealDelayMs = 80;
    private const int EdgeZone = 20;
    private bool _visible = true;
    private bool _drag;
    private DockEdge _edge = DockEdge.Top;
    private float _offset, _requestedOffset, _grabOffset;
    private float? _dragStart;
    private Point? _releasedAt;
    private bool _overBar, _overGrip, _inSensor;
    private int _revealId;
    private readonly Ref<Element> _bar = new();
    private int _hideId;
    private IRemoteSessionClient Session => vm.Session;

    public static Window Open(MainWindowViewModel dashboard, HostItemViewModel host, Window main)
    {
        var window = App.CreateWindow(host.Name, 1280, 800);
        window.Theme = App.ResolveTheme(dashboard.Settings.Theme);
        window.MinWidth = 640;
        window.MinHeight = 420;
        var vm = new SessionWindowViewModel(host, dashboard.Localization, dashboard.SaveHostMetadata)
            { IsHudPinned = dashboard.Settings.PinToolbar };
        var page = new SessionPage(vm, window, main);
        window.Content = page;
        window.Opened += async w =>
        {
            page._screen.Current?.Focus();
            if (dashboard.Settings.StartFullscreen) w.WindowState = WindowState.FullScreen;
            w.Host!.FrameCompleted += page.OnFrame;
            try { await vm.StartAsync(); }
            catch (Exception ex) { vm.Status = ex.Message; }
        };
        window.Activated += _ => page.Invalidate();
        window.Deactivated += _ => { page.Sensor(false); page.SetInside(false); page.EndDrag(); page._overGrip = false; page._overBar = false; MacCursor.SetOpenHand(false); page.Release(); page.HideLater(); page._nativeCursor.Apply(false); };
        window.Closed += async _ =>
        {
            MacCursor.SetOpenHand(false);
            page._nativeCursor.Dispose();
            page._closed.Cancel();
            vm.SaveThumbnail();
            page._frame?.Dispose();
            page._cursor?.Dispose();
            await vm.DisposeAsync();
        };
        window.Show();
        return window;
    }

    protected override void OnMount()
    {
        base.OnMount();
        // Mount runs before the native window is shown and WindowOpened fires.
        if (window.Host is { } host)
            FluentTheme.SetVariant(host.Root, (FluentThemeVariant)window.Options.Theme);
        Session.FrameReady += FrameReady;
        Session.CursorReceived += CursorReceived;
        Session.HelloReceived += Hello;
        vm.RemoteClipboardArrived += Copy;
        vm.LocalClipboardTextRequested += Read;
        vm.CaptureThumbnailRequested += Thumbnail;
        HideLater();
    }

    protected override void OnUnmount()
    {
        MacCursor.SetOpenHand(false);
        _nativeCursor.Dispose();
        EndDrag();
        _cursorCheck?.Dispose();
        _cursorCheck = null;
        Session.FrameReady -= FrameReady;
        Session.CursorReceived -= CursorReceived;
        Session.HelloReceived -= Hello;
        vm.RemoteClipboardArrived -= Copy;
        vm.LocalClipboardTextRequested -= Read;
        vm.CaptureThumbnailRequested -= Thumbnail;
        if (window.Host is { } host) host.FrameCompleted -= OnFrame;
        base.OnUnmount();
    }

    private async void Copy(string text)
    {
        try { await Platform.Clipboard.SetTextAsync(text); }
        catch (Exception ex) { vm.Status = ex.Message; }
    }
    private Task<string?> Read() => Platform.Clipboard.GetTextAsync();
    private void Hello(ServerMessageDto _) => App.Post(() => { _size = default; Resize(); ReleasePointer(); _held.Clear(); RevealToolbar(); });

    private void FrameReady()
    {
        if (Interlocked.Exchange(ref _pending, 1) == 0) App.Post(Present);
    }

    private void Present()
    {
        Interlocked.Exchange(ref _pending, 0);
        if (_closed.IsCancellationRequested) return;
        int w = Session.FrameWidth, h = Session.FrameHeight;
        if (w <= 0 || h <= 0) return;
        if (_frame == null || _frame.Width != w || _frame.Height != h)
        {
            var next = new Bitmap(new PixelSize(w,h), PixelFormat.Bgra8888);
            if (!Session.CopyFramebufferTo(next.Address, next.RowBytes, w, h))
            {
                next.Dispose();
                return;
            }
            _frame?.Dispose();
            _frame = next;
            _image = ImageSource.FromBitmap(_frame);
            Invalidate();
        }
        else if (!Session.CopyFramebufferTo(_frame.Address, _frame.RowBytes, w, h)) return;
        _frame.Invalidate();
        _picture.Current?.MarkDirty(ElementDirtyFlags.Paint);
        window.Host?.RequestFrame();
    }

    private bool Thumbnail(string path)
    {
        if (_frame is not { IsDisposed:false } f) return false;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var tmp = path + ".tmp";
            int width = Math.Min(f.Width, 720), height = Math.Max(1, width * f.Height / f.Width);
            if (width == f.Width && height == f.Height)
            {
                PngCodec.Save(f, tmp);
            }
            else
            {
                using var small = new Bitmap(new PixelSize(width, height), f.Format);
                for (int y = 0; y < height; y++)
                {
                    int sy0 = y * f.Height / height;
                    int sy1 = Math.Max(sy0 + 1, (y + 1) * f.Height / height);
                    var dst = small.GetRow(y);
                    for (int x = 0; x < width; x++)
                    {
                        int sx0 = x * f.Width / width;
                        int sx1 = Math.Max(sx0 + 1, (x + 1) * f.Width / width);
                        int r = 0, g = 0, b = 0, a = 0, count = 0;
                        for (int sy = sy0; sy < sy1; sy++)
                        {
                            var src = f.GetRow(sy);
                            for (int sx = sx0; sx < sx1; sx++)
                            {
                                int i = sx * 4;
                                b += src[i];
                                g += src[i + 1];
                                r += src[i + 2];
                                a += src[i + 3];
                                count++;
                            }
                        }
                        int di = x * 4;
                        dst[di] = (byte)(b / count);
                        dst[di + 1] = (byte)(g / count);
                        dst[di + 2] = (byte)(r / count);
                        dst[di + 3] = (byte)(a / count);
                    }
                }
                PngCodec.Save(small, tmp);
            }
            File.Move(tmp, path, overwrite: true);
            return true;
        }
        catch (Exception) { return false; }
    }

    private void OnFrame(UIHost host)
    {
        if (_bar.Current is { } bar)
        {
            // Measure after wrapping or switching orientation, without including the slide transform.
            var bounds = bar.BoundingRect;
            float length = _edge.Vertical() ? bounds.Height : bounds.Width;
            if (_dragStart is { } start)
            {
                // Convert the grip position to a center offset using the new layout's length.
                _requestedOffset = start + length / 2 - EdgeSpan / 2;
                if (!_drag) _dragStart = null;
            }
            var offset = ToolbarDock.Offset(_requestedOffset, EdgeSpan, length);
            if (_offset != offset)
            {
                _offset = offset;
                Invalidate();
            }
            else if (_releasedAt is { } point)
            {
                _releasedAt = null;
                if (!bar.GetBoundingClientRect().Contains(point))
                {
                    _overBar = _overGrip = false;
                    MacCursor.SetOpenHand(false);
                    HideLater();
                }
            }
        }
        CheckClientBoundary();
        if (_size != window.ClientSize)
        {
            Resize();
            Invalidate();
        }
    }

    private async void Resize()
    {
        _size = window.ClientSize;
        var id = ++_resizeId;
        if (!vm.AutoResize || !Session.SupportsResize) return;
        await Task.Delay(100);
        if (_closed.IsCancellationRequested || id != _resizeId || !Session.IsConnected) return;
        int w = (int)Math.Round(_size.Width * Session.ResizeScale) & ~1;
        int h = (int)Math.Round(_size.Height * Session.ResizeScale) & ~1;
        if (w >= 320 && h >= 240 && (w != Session.DesktopWidth || h != Session.DesktopHeight))
            Session.SendResize(w, h);
    }

    private void RevealToolbar()
    {
        if (!_visible)
        {
            _visible = true;
            Invalidate();
        }
        HideLater();
    }

    private async void HideLater()
    {
        int id = ++_hideId;
        if (!_visible || vm.IsHudPinned || _filesOpen || _drag || _overBar || _inSensor) return;
        await Task.Delay(IdleDelayMs);
        if (id != _hideId || !IsMounted || vm.IsHudPinned || _filesOpen || _drag || _overBar || _inSensor) return;
        _visible = false;
        Invalidate();
    }

    private async void Sensor(bool inside)
    {
        if (_inSensor == inside) return;
        _inSensor = inside;
        var id = ++_revealId;
        if (!inside) { HideLater(); return; }
        ++_hideId;
        if (_visible) return;
        // Ignore quick passes over the edge and never interrupt a remote drag.
        await Task.Delay(RevealDelayMs);
        if (id != _revealId || !IsMounted || _remoteButtons != PointerButtons.None || _drag) return;
        RevealToolbar();
    }

    internal void Fullscreen() => window.WindowState = window.WindowState == WindowState.FullScreen
        ? WindowState.Normal : WindowState.FullScreen;
    internal void ShowDevices() { vm.SaveThumbnail(); App.Restore(main); }
    internal void RequestKeyframe() => Session.RequestKeyframe();
    internal void PushClipboard() => vm.PushClipboardCommand.Execute(null);
    internal void TogglePin()
    {
        vm.IsHudPinned = !vm.IsHudPinned;
        RevealToolbar();
    }

    private float EdgeSpan => _edge.Vertical() ? window.ClientSize.Height : window.ClientSize.Width;
    private float AlongEdge(Point p) => _edge.Vertical() ? p.Y : p.X;
    private bool NearEdge(Point p) =>
        _edge.Distance(p.X, p.Y, window.ClientSize.Width, window.ClientSize.Height) is >= 0 and <= EdgeZone;

    private void DragToolbar(Point point)
    {
        var size = window.ClientSize;
        var next = ToolbarDock.Nearest(_edge, point.X, point.Y, size.Width, size.Height);
        if (next != _edge)
        {
            _edge = next;
            // The grip is at the start of both layouts.
            _grabOffset = 16;
        }
        _dragStart = AlongEdge(point) - _grabOffset;
        Invalidate();
    }

    private void EndDrag()
    {
        if (!_drag) return;
        _drag = false;
        MacCursor.Pop();
        if (_overGrip) MacCursor.SetOpenHand(true);
        UpdateSystemCursor();
        Invalidate();
        HideLater();
    }

    private Div Toolbar()
    {
        Node Command(AwAUI.Svg.SvgDocument glyph, string key, Action action, bool connected = false) =>
            new AwAUI.UI.Button
            {
                Class = key == "Disconnect" ? "hudCmd disconnect" : "hudCmd",
                Children = [Icon(glyph, 14), new Text(T(key))],
                Disabled = connected && !vm.IsConnected,
                OnPointerDown = e => e.StopPropagation(),
                OnClick = _ => action()
            };
        var pin = new AwAUI.UI.Button
        {
            Class = vm.IsHudPinned ? "hudCmd pin pinned" : "hudCmd pin", AriaLabel = vm.HudPinTooltip,
            OnPointerDown = e => e.StopPropagation(), OnClick = _ => TogglePin(), Children = [Icon(Icons.Pin, 14)]
        };
        var displays = vm.HasMultipleDisplays ? Box("displayChoice", Select(vm.Displays.Select(d => d.Name).ToArray(),
            vm.SelectedDisplay == null ? 0 : vm.Displays.IndexOf(vm.SelectedDisplay), i => vm.SelectedDisplay = vm.Displays[i])) : null;
        if (displays != null) displays.OnPointerDown = e => e.StopPropagation();
        var grip = Label("⠿", "grip");
        grip.OnPointerEnter = _ => { _overGrip = true; if (!_drag) MacCursor.SetOpenHand(true); };
        grip.OnPointerLeave = _ => { _overGrip = false; if (!_drag) MacCursor.SetOpenHand(false); };
        var bar = Box("bar dock" + _edge + (_edge.Vertical() ? " vertical" : "") + (_drag ? " dragging" : "") +
            (!_visible && !vm.IsHudPinned && vm.IsConnected ? " hidden" : ""),
            grip, new AwAUI.Controls.ToolTip { Content = vm.HudPinTooltip, Children = [pin] },
            Command(Icons.Back, "Devices", ShowDevices), Box("divider"),
            Box(vm.IsConnected ? "dot online" : "dot"), Label(vm.SessionName, "sessionName clip"),
            Box("stats", Label(vm.FrameRate, "fps"), Label(vm.Bitrate, "rate"), Label(vm.DecodeTime, "decode")), displays, Command(Icons.Refresh, "Keyframe", RequestKeyframe, true),
            Command(Icons.Copy, "Clipboard", PushClipboard, true),
            Session.SupportsFiles || vm.Host.Protocol == VoxlClient.Core.Storage.DesktopProtocol.Voxl
                ? Command(Icons.Folder, "Files", ToggleFiles, true) : null,
            Command(Icons.Fullscreen, "Fullscreen", Fullscreen), Command(Icons.Close, "Disconnect", window.Close));
        bar.Ref = _bar;
        bar.Style = FormattableString.Invariant($"{(_edge.Vertical() ? "top" : "left")}:calc(50% + {_offset}px)");
        bar.OnPointerEnter = _ =>
        {
            _overBar = true;
            Sensor(false);
            SetInside(false);
            ++_hideId;
            // Reverse a slide-out if the pointer catches the toolbar before it leaves.
            if (!_visible) { _visible = true; Invalidate(); }
        };
        bar.OnPointerLeave = _ => { _releasedAt = null; _overBar = false; UpdateSystemCursor(); HideLater(); };
        grip.OnPointerDown = e =>
        {
            if (e.Button != PointerButtons.Left) return;
            _dragStart = null;
            _drag = true;
            ++_hideId;
            Invalidate();
            MacCursor.SetOpenHand(false);
            UpdateSystemCursor();
            var rect = _bar.Current!.GetBoundingClientRect();
            _grabOffset = AlongEdge(e.Position) - (_edge.Vertical() ? rect.Y : rect.X);
            _releasedAt = null;
            e.CurrentTarget?.SetPointerCapture(e.PointerId);
            MacCursor.PushClosedHand();
        };
        grip.OnPointerMove = e =>
        {
            if (_drag) DragToolbar(e.Position);
        };
        grip.OnPointerUp = grip.OnPointerCancel = e =>
        {
            if (!_drag) return;
            _releasedAt = e.Position;
            e.CurrentTarget?.ReleasePointerCapture(e.PointerId);
            EndDrag();
        };
        return bar;
    }

    protected override Node Build()
    {
        var screen = new Div
        {
            Class = "screen", Ref = _screen, TabIndex = 0,
            OnPointerDown = e => Pointer(e, true), OnPointerUp = e => Pointer(e, false),
            OnPointerMove = Move, OnWheel = Scroll, OnBlur = _ => Release(), OnPointerCancel = _ => Release(),
            OnPointerLeave = _ => { Sensor(false); SetInside(false); },
            OnKeyDown = KeyDown, OnKeyUp = KeyUp, OnCompositionEnd = e => TextInput(e.Data),
            Children = [_image == null ? null : new Image { Class = "screen remoteFrame", Style = "pointer-events:none",
                Ref = _picture, Source = _image, Alt = vm.SessionName }]
        };
        if (!OperatingSystem.IsMacOS() && ShowRemoteCursor) screen.Style = "cursor:none";
        screen.OnPointerEnter = e =>
        {
            // A title-bar press may re-enter the content view during a native window drag.
            if (OperatingSystem.IsMacOS() && e.Buttons != PointerButtons.None && _remoteButtons == PointerButtons.None) return;
            _mouse = e.Position;
            Sensor(!_drag && !_overBar && _remoteButtons == PointerButtons.None && NearEdge(_mouse));
            SetInside(!_drag && !_overBar && Map(_mouse, false) != null);
            if (window.IsActive && !_filesOpen) _screen.Current?.Focus();
        };
        var root = Box("root session", screen, CursorNode(), Toolbar(),
            !vm.IsConnected
                ? Box("connectOverlay",
                    Box("connectCard col",
                        !vm.IsWaitingToRetry ? Box("spinner") : null,
                        Label(vm.SessionName, "connectTitle"),
                        Label(vm.Status, "connectStatus"),
                        vm.IsWaitingToRetry
                            ? Box("connectActions row",
                                Btn(T("RetryNow"), () => vm.RetryNowCommand.Execute(null), true))
                            : null))
                : null,
            _filesOpen ? FilesPanel() : null,
            _transfer != null ? Box("floating toast panel col", Label(_transfer), Meter(_progress)) : null,
            _dropping ? Box("drop", Icon(Icons.Upload, 22), Label(T("FilesDropHint"))) : null);
        root.OnDragLeave = _ => { _dropping = false; Invalidate(); };
        root.OnKeyDownCapture = e =>
        {
            if (e.PhysicalKey == PhysicalKey.F11 ||
                (e.PhysicalKey == PhysicalKey.KeyF && e.Modifiers == (KeyModifiers.Control | KeyModifiers.Meta)))
            {
                if (!e.IsRepeat) Fullscreen();
            }
            else if (e.HasPrimaryModifier && e.PhysicalKey == PhysicalKey.KeyK && e.Modifiers.HasFlag(KeyModifiers.Shift))
                Session.RequestKeyframe();
            else return;
            e.PreventDefault();
            e.StopPropagation();
        };
        root.OnDragOver = DragOver;
        root.OnDrop = Drop;
        return root;
    }
}
