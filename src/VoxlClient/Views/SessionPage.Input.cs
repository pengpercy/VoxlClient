using AwAUI.Graphics;
using VoxlClient.Core.Protocol;

namespace VoxlClient.Views;

internal sealed partial class SessionPage
{
    private readonly Dictionary<string,uint> _held = [];
    private readonly Helpers.MacCursor _nativeCursor = new();
    private Bitmap? _cursor;
    private byte[]? _cursorPixels;
    private int _cursorW, _cursorH, _cursorHotX, _cursorHotY;
    private readonly Ref<Element> _pointer = new();
    private Point _mouse, _hot;
    private bool _inside, _cursorSet;
    private PointerButtons _remoteButtons;
    private long? _capturedPointer;
    private bool ShowRemoteCursor => _cursorSet && _inside && !_overBar && !_drag && window.IsActive && Session.IsConnected;
    private bool Writable => Session.IsConnected && !Session.IsReadOnly;

    private void CursorReceived(CursorPacket packet) => App.Post(() =>
    {
        if (_closed.IsCancellationRequested) return;
        bool firstCursor = !_cursorSet;
        _cursorSet = true;
        int w = packet.Width, h = packet.Height;
        if (_cursor != null && _cursorW == w && _cursorH == h &&
            _cursorHotX == packet.HotX && _cursorHotY == packet.HotY &&
            _cursorPixels != null && _cursorPixels.AsSpan().SequenceEqual(packet.RgbaPixels))
        {
            return;
        }
        var old = _cursor;
        Bitmap? next = null;
        if (w > 0 && h > 0 && (long)w * h * 4 == packet.RgbaPixels.Length)
        {
            next = new Bitmap(new PixelSize(w, h));
            for (int y = 0; y < h; y++)
            {
                var row = next.GetRow(y);
                packet.RgbaPixels.AsSpan(y * w * 4, w * 4).CopyTo(row);
                for (int i = 0; i < row.Length; i += 4)
                    for (int c = 0; c < 3; c++) row[i + c] = (byte)(row[i + c] * row[i + 3] / 255);
            }
            _hot = new Point(packet.HotX, packet.HotY);
            _cursorPixels = packet.RgbaPixels.ToArray();
            _cursorW = w; _cursorH = h; _cursorHotX = packet.HotX; _cursorHotY = packet.HotY;
        }
        else
        {
            _cursorPixels = null;
            _cursorW = _cursorH = 0;
        }
        _cursor = next;
        if (OperatingSystem.IsMacOS())
        {
            CheckClientBoundary();
            _nativeCursor.Replace(next, _hot);
            if (firstCursor && ShowRemoteCursor) UpdateSystemCursor();
        }
        else Invalidate();
        if (old != null) App.Post(old.Dispose);
    });

    private Node? CursorNode()
    {
        if (OperatingSystem.IsMacOS() || _cursor == null || !ShowRemoteCursor) return null;
        var scale = Math.Min(1f, 26f / Math.Max(_cursor.Width, _cursor.Height));
        return new Image { Ref = _pointer, Source = ImageSource.FromBitmap(_cursor), Alt = "Cursor",
            Style = FormattableString.Invariant($"position:absolute;pointer-events:none;left:{_mouse.X-_hot.X*scale}px;top:{_mouse.Y-_hot.Y*scale}px;width:{_cursor.Width*scale}px;height:{_cursor.Height*scale}px") };
    }

    private (int X,int Y)? Map(Point p, bool clampOutside = true)
    {
        int w = Session.DesktopWidth, h = Session.DesktopHeight;
        if (w <= 0 || h <= 0 || _screen.Current is not { } element) return null;
        var box = element.GetBoundingClientRect();
        return DesktopViewport.Map(p.X - box.X, p.Y - box.Y, box.Width, box.Height,
            _frame?.Width ?? w, _frame?.Height ?? h, w, h, clampOutside);
    }

    private IDisposable? _cursorCheck;

    // AppKit owns non-client clicks. A frame, timer or activation must never
    // put the remote cursor back while the system is handling a title-bar gesture.
    private void CheckClientBoundary()
    {
        if (!OperatingSystem.IsMacOS() || !_inside) return;
        if (!window.IsActive || !Session.IsConnected || !Helpers.MacCursor.IsInClientArea(window))
        {
            Sensor(false);
            SetInside(false);
        }
    }

    private void UpdateSystemCursor()
    {
        if (!OperatingSystem.IsMacOS()) return;
        CheckClientBoundary();
        _nativeCursor.Apply(ShowRemoteCursor);
        if (ShowRemoteCursor && _cursorCheck == null) ScheduleCursorCheck();
    }

    private void ScheduleCursorCheck()
    {
        // Static desktops may stop delivering frames. This check only restores local control.
        _cursorCheck = window.Host?.Root.Clock?.Schedule(TimeSpan.FromMilliseconds(33), () =>
        {
            _cursorCheck = null;
            if (!IsMounted || _closed.IsCancellationRequested || !_inside) return;
            CheckClientBoundary();
            if (ShowRemoteCursor) ScheduleCursorCheck();
        });
    }

    private void SetInside(bool inside)
    {
        if (_inside == inside) return;
        _inside = inside;
        if (OperatingSystem.IsMacOS())
        {
            if (inside) UpdateSystemCursor();
            else _nativeCursor.Apply(false);
        }
        else Invalidate();
    }

    private bool OverDesktop(Point point) =>
        !_drag && !_overBar && window.Host?.Pipeline.HitTest(point) is { } hit && hit == _screen.Current;

    private void Move(PointerEvent e)
    {
        _mouse = e.Position;
        // Capture keeps delivering moves even across local controls and outside the window.
        bool dragging = _remoteButtons != PointerButtons.None;
        if (OperatingSystem.IsMacOS() && !dragging && e.Buttons != PointerButtons.None)
        {
            SetInside(false);
            return;
        }
        var mapped = Map(_mouse, false);
        SetInside(mapped != null && (!dragging || OverDesktop(_mouse)) && !_overBar && !_drag);
        Sensor(!dragging && !_drag && !_overBar && NearEdge(_mouse));
        if (!_inside)
        {
            if (dragging && Writable && Map(_mouse) is { } edge) Session.SendMouseMove(edge.X, edge.Y);
            return;
        }
        if (OperatingSystem.IsMacOS())
        {
            if (ShowRemoteCursor && e.Buttons == PointerButtons.None) UpdateSystemCursor();
        }
        else if (_cursor != null)
        {
            if (_pointer.Current is { } pointer)
            {
                float scale = Math.Min(1f, 26f / Math.Max(_cursor.Width, _cursor.Height));
                pointer.SetStyleOverride("left", FormattableString.Invariant($"{_mouse.X - _hot.X * scale}px"));
                pointer.SetStyleOverride("top", FormattableString.Invariant($"{_mouse.Y - _hot.Y * scale}px"));
            }
            else Invalidate();
        }
        if (Writable && mapped is { } p) Session.SendMouseMove(p.X,p.Y);
    }

    private void Pointer(PointerEvent e, bool down)
    {
        int button = e.Button switch
        {
            PointerButtons.Left => 1, PointerButtons.Middle => 2, PointerButtons.Right => 3,
            PointerButtons.X1 => 8, PointerButtons.X2 => 9, _ => 0
        };
        if (button == 0 || (_capturedPointer != null && _capturedPointer != e.PointerId)) return;
        if (!Writable) { ReleasePointer(); return; }
        if (down)
        {
            if (!OverDesktop(e.Position) || Map(e.Position, false) == null) return;
            _screen.Current?.Focus();
            _capturedPointer = e.PointerId;
            _screen.Current?.SetPointerCapture(e.PointerId);
            _remoteButtons |= e.Button;
        }
        else if ((_remoteButtons & e.Button) == 0)
        {
            // A local click may finish over the video after a toolbar action or window move.
            return;
        }
        Move(e);
        Session.SendMouseButton(button, down);
        if (!down)
        {
            _remoteButtons &= ~e.Button;
            if (_remoteButtons == PointerButtons.None) ReleasePointer();
        }
    }

    private void Scroll(WheelEvent e)
    {
        if (!Writable || !OverDesktop(e.Position) || Map(e.Position, false) is not { } p) return;
        Session.SendMouseMove(p.X,p.Y);
        var scale = Math.Max(Session.DesktopWidth / Math.Max(1f, _size.Width), Session.DesktopHeight / Math.Max(1f, _size.Height));
        Session.SendScroll(e.DeltaX * scale, e.DeltaY * scale);
        e.PreventDefault();
    }

    private static string KeyName(KeyEvent e) =>
        X11KeysymMapper.NormalizePhysicalKey(e.PhysicalKey.ToString(), e.Key);

    private void KeyDown(KeyEvent e)
    {
        if (!Writable || e.IsComposing) return;
        var name = KeyName(e);
        bool mac = OperatingSystem.IsMacOS();
        var sym = X11KeysymMapper.FromKeyName(name, e.Modifiers.HasFlag(KeyModifiers.Shift), mac, Session.RemoteIsMac);
        if (sym == 0) { if (e.Text != null) TextInput(e.Text); return; }
        e.PreventDefault();
        if (name == "V" && e.HasPrimaryModifier) { _ = Paste(sym); return; }
        Session.SendKey(sym,true);
        if (mac && e.Modifiers.HasFlag(KeyModifiers.Meta) && X11KeysymMapper.MapModifier(name, mac, Session.RemoteIsMac) == 0)
            Session.SendKey(sym,false);
        else _held[name] = sym;
    }

    private void KeyUp(KeyEvent e)
    {
        if (_held.Remove(KeyName(e), out var sym) && Writable)
        {
            Session.SendKey(sym,false);
            e.PreventDefault();
        }
    }

    private void TextInput(string text)
    {
        if (!Writable) return;
        foreach (var sym in X11KeysymMapper.EnumerateTextKeysyms(text))
        {
            Session.SendKey(sym,true);
            Session.SendKey(sym,false);
        }
    }

    private async Task Paste(uint sym)
    {
        try
        {
            if (Session.Files is { Upload:true } files && await Platform.Clipboard.GetFilesAsync() is { Count: >0 } items)
            {
                await Upload(items, files.Dir, null);
                return;
            }
            if (await Read() is { Length:>0 } text)
            {
                Session.SendClipboardText(text);
                await Task.Delay(25);
            }
            if (!Writable || _closed.IsCancellationRequested) return;
            Session.SendKey(sym,true);
            Session.SendKey(sym,false);
        }
        catch (Exception ex) { Notify(ex.Message); }
    }

    private void ReleasePointer()
    {
        _remoteButtons = PointerButtons.None;
        var captured = _capturedPointer;
        _capturedPointer = null;
        if (captured is { } id) _screen.Current?.ReleasePointerCapture(id);
    }

    private void Release()
    {
        ReleasePointer();
        _held.Clear();
        if (Writable) Session.SendReleaseAll();
    }
}
