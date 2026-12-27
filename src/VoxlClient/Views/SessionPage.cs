using AwAUI.Graphics;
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
    private bool _visible = true;
    private bool _drag;
    private float _left, _top;
    private Point _origin, _start;
    private bool _overBar, _inSensor;
    private int _revealId;
    private readonly Ref<Element> _bar = new();
    private int _hideId;
    private VoxlSessionClient Session => vm.Session;

    public static Window Open(MainWindowViewModel dashboard, HostItemViewModel host, Window main)
    {
        var window = App.CreateWindow(host.Name, 1280, 800);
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
        window.Deactivated += _ => { page.EndDrag(); page.Release(); };
        window.Closed += async _ =>
        {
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
        Session.FrameReady += FrameReady;
        Session.CursorReceived += CursorReceived;
        Session.HelloReceived += Hello;
        vm.RemoteClipboardArrived += Copy;
        vm.LocalClipboardTextRequested += Read;
        vm.CaptureThumbnailRequested += Thumbnail;
        HideLater(3000);
    }

    protected override void OnUnmount()
    {
        EndDrag();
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
    private void Hello(ServerMessageDto _) => App.Post(() => { _size = default; Resize(); _held.Clear(); });

    private void FrameReady()
    {
        if (Interlocked.Exchange(ref _pending, 1) == 0) App.Post(Present);
    }

    private void Present()
    {
        Interlocked.Exchange(ref _pending, 0);
        if (_closed.IsCancellationRequested) return;
        var decoder = Session.Decoder;
        int w = decoder.Width, h = decoder.Height;
        if (w <= 0 || h <= 0) return;
        if (_frame == null || _frame.Width != w || _frame.Height != h)
        {
            _frame?.Dispose();
            _frame = new Bitmap(new PixelSize(w,h), PixelFormat.Bgra8888);
            _image = ImageSource.FromBitmap(_frame);
            Invalidate();
        }
        if (!decoder.CopyFramebufferTo(_frame.Address, _frame.RowBytes, w, h)) return;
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
            int width = Math.Min(f.Width, 480), height = Math.Max(1, width * f.Height / f.Width);
            using var small = new Bitmap(new PixelSize(width, height), f.Format);
            for (int y = 0; y < height; y++)
            {
                var src = f.GetRow(y * f.Height / height);
                var dst = small.GetRow(y);
                for (int x = 0; x < width; x++)
                    src.Slice(x * f.Width / width * 4, 4).CopyTo(dst[(x * 4)..]);
            }
            PngCodec.Save(small, path);
            return true;
        }
        catch (Exception) { return false; }
    }

    private void OnFrame(UIHost host)
    {
        if (_size != window.ClientSize)
        {
            Position(_left, _top);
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

    private async void HideLater(int delay = 2500)
    {
        int id = ++_hideId;
        await Task.Delay(delay);
        if (id != _hideId || !IsMounted || vm.IsHudPinned || _drag || _overBar || _top > 0 || _filesOpen) return;
        _visible = false;
        Invalidate();
    }

    private async void Sensor(bool inside)
    {
        if (_inSensor == inside) return;
        _inSensor = inside;
        var id = ++_revealId;
        if (!inside || _visible) return;
        await Task.Delay(650);
        if (id != _revealId || !IsMounted) return;
        _visible = true;
        Invalidate();
        HideLater();
    }

    internal void Fullscreen() => window.WindowState = window.WindowState == WindowState.FullScreen
        ? WindowState.Normal : WindowState.FullScreen;
    internal void ShowDevices() { vm.SaveThumbnail(); App.Restore(main); }
    internal void RequestKeyframe() => Session.RequestKeyframe();
    internal void PushClipboard() => vm.PushClipboardCommand.Execute(null);
    internal void TogglePin()
    {
        vm.IsHudPinned = !vm.IsHudPinned;
        _visible = true;
        HideLater(2000);
    }

    private void Position(float x, float y)
    {
        var bounds = _bar.Current?.BoundingRect ?? default;
        var limit = Math.Max(0, (window.ClientSize.Width - bounds.Width) / 2);
        _left = Math.Clamp(x, -limit, limit);
        _top = y <= 12 ? 0 : Math.Min(y, Math.Max(0, window.ClientSize.Height - bounds.Height));
    }

    private void EndDrag()
    {
        if (!_drag) return;
        _drag = false;
        MacCursor.Pop();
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
        var bar = Box("bar" + (_top == 0 ? " docked" : "") +
            (!_visible && !vm.IsHudPinned && vm.IsConnected ? " hidden" : ""),
            Label("⠿", "grip"), new AwAUI.Controls.ToolTip { Content = vm.HudPinTooltip, Children = [pin] },
            Command(Icons.Back, "Devices", ShowDevices), Box("divider"),
            Box(vm.IsConnected ? "dot online" : "dot"), Label(vm.SessionName, "sessionName clip"),
            Label(vm.TelemetryText, "stats"), displays, Command(Icons.Refresh, "Keyframe", RequestKeyframe, true),
            Command(Icons.Copy, "Clipboard", PushClipboard, true), Command(Icons.Folder, "Files", ToggleFiles, true),
            Command(Icons.Fullscreen, "Fullscreen", Fullscreen), Command(Icons.Close, "Disconnect", window.Close));
        bar.Ref = _bar;
        bar.Style = FormattableString.Invariant($"left:calc(50% + {_left}px);top:{_top}px");
        bar.OnPointerEnter = _ => { _overBar = true; ++_hideId; Sensor(false); };
        bar.OnPointerLeave = _ => { _overBar = false; HideLater(); };
        bar.OnPointerDown = e =>
        {
            if (e.Button != PointerButtons.Left) return;
            _drag = true;
            _origin = e.Position;
            _start = new Point(_left, _top);
            e.CurrentTarget?.SetPointerCapture(e.PointerId);
            MacCursor.PushClosedHand();
        };
        bar.OnPointerMove = e =>
        {
            if (!_drag) return;
            Position(_start.X + e.Position.X - _origin.X, _start.Y + e.Position.Y - _origin.Y);
            Invalidate();
        };
        bar.OnPointerUp = bar.OnPointerCancel = e =>
        {
            if (!_drag) return;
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
            OnPointerLeave = _ => { Sensor(false); _inside = false; Invalidate(); },
            OnKeyDown = KeyDown, OnKeyUp = KeyUp, OnCompositionEnd = e => TextInput(e.Data),
            Children = [_image == null ? null : new Image { Class = "screen", Style = "pointer-events:none",
                Ref = _picture, Source = _image, Alt = vm.SessionName }]
        };
        if (_cursorSet) screen.Style = "cursor:none";
        screen.OnPointerEnter = _ => { if (window.IsActive && !_filesOpen) _screen.Current?.Focus(); };
        var root = Box("root session", screen, CursorNode(), Toolbar(),
            !vm.IsConnected ? Label(vm.Status, "floating status") : null,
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
