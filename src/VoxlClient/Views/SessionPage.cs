using AwAUI.Graphics;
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
    private float _left = 12;
    private float _offset;
    private int _hideId;
    private VoxlSessionClient Session => vm.Session;

    public static Window Open(MainWindowViewModel dashboard, HostItemViewModel host, Window main)
    {
        var window = App.CreateWindow(host.Name, 1200, 760);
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
        window.Deactivated += _ => page.Release();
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
        HideLater();
    }

    protected override void OnUnmount()
    {
        Session.FrameReady -= FrameReady;
        Session.CursorReceived -= CursorReceived;
        Session.HelloReceived -= Hello;
        vm.RemoteClipboardArrived -= Copy;
        vm.LocalClipboardTextRequested -= Read;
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
            _left = Math.Clamp(_left, 0, Math.Max(0, window.ClientSize.Width - 640));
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

    private async void HideLater()
    {
        int id = ++_hideId;
        await Task.Delay(1800);
        if (id != _hideId || vm.IsHudPinned || _drag || !IsMounted) return;
        _visible = false;
        Invalidate();
    }

    private void Fullscreen() => window.WindowState = window.WindowState == WindowState.FullScreen
        ? WindowState.Normal : WindowState.FullScreen;

    private Div Toolbar()
    {
        var grip = Label("⠿", "nav");
        grip.Style = _drag ? "cursor:grabbing" : "cursor:grab";
        grip.OnPointerDown = e =>
        {
            _drag = true;
            _offset = e.Position.X - _left;
            e.CurrentTarget?.SetPointerCapture(e.PointerId);
            Invalidate();
        };
        grip.OnPointerMove = e =>
        {
            if (!_drag) return;
            _left = Math.Clamp(e.Position.X - _offset, 0, Math.Max(0, window.ClientSize.Width - 640));
            Invalidate();
        };
        grip.OnPointerUp = grip.OnPointerCancel = e =>
        {
            _drag = false;
            e.CurrentTarget?.ReleasePointerCapture(e.PointerId);
            Invalidate();
        };
        var bar = Box("floating bar", grip,
            IconButton(Icons.Pin, vm.HudPinTooltip, () => { vm.IsHudPinned = !vm.IsHudPinned; HideLater(); }, vm.IsHudPinned),
            Btn(T("Devices"), () => { vm.SaveThumbnail(); App.Restore(main); }),
            Btn(T("Keyframe"), Session.RequestKeyframe),
            Btn(T("Clipboard"), () => vm.PushClipboardCommand.Execute(null)),
            Btn(T("Files"), ToggleFiles),
            Btn(T("Fullscreen"), Fullscreen),
            Btn(T("Disconnect"), () => window.Close()),
            vm.HasMultipleDisplays ? Select(vm.Displays.Select(d => d.Name).ToArray(),
                vm.SelectedDisplay == null ? 0 : vm.Displays.IndexOf(vm.SelectedDisplay), i => vm.SelectedDisplay = vm.Displays[i]) : null);
        bar.Style = FormattableString.Invariant($"top:8px;left:{_left}px;max-width:100%;flex-wrap:wrap");
        bar.OnPointerEnter = _ => ++_hideId;
        bar.OnPointerLeave = _ => HideLater();
        return bar;
    }

    protected override Node Build()
    {
        var screen = new Div
        {
            Class = "screen", Ref = _screen, TabIndex = 0,
            OnPointerDown = e => Pointer(e, true), OnPointerUp = e => Pointer(e, false),
            OnPointerMove = Move, OnWheel = Scroll, OnBlur = _ => Release(), OnPointerCancel = _ => Release(),
            OnPointerLeave = _ => { _inside = false; Invalidate(); },
            OnKeyDown = KeyDown, OnKeyUp = KeyUp, OnCompositionEnd = e => TextInput(e.Data),
            Children = [_image == null ? null : new Image { Class = "screen", Style = "pointer-events:none",
                Ref = _picture, Source = _image, Alt = vm.SessionName }]
        };
        if (_cursorSet) screen.Style = "cursor:none";
        screen.OnPointerEnter = _ => { if (window.IsActive && !_filesOpen) _screen.Current?.Focus(); };
        var status = Label(_transfer ?? (vm.IsConnected && vm.TelemetryText.Length > 0 ? vm.TelemetryText : vm.Status), "floating bar");
        status.Style = "bottom:10px;left:12px;pointer-events:none";
        var showBar = _visible || vm.IsHudPinned || !vm.IsConnected;
        var root = Box("root", screen, CursorNode(), showBar ? Toolbar() : null,
            _transfer != null || showBar ? status : null, _filesOpen ? FilesPanel() : null);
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
