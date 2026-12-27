using AwAUI.Graphics;
using VoxlClient.Core.Protocol;

namespace VoxlClient.Views;

internal sealed partial class SessionPage
{
    private readonly Dictionary<string,uint> _held = [];
    private Bitmap? _cursor;
    private byte[]? _cursorPixels;
    private int _cursorW, _cursorH, _cursorHotX, _cursorHotY;
    private readonly Ref<Element> _pointer = new();
    private Point _mouse, _hot;
    private bool _inside, _cursorSet;
    private bool Writable => Session.IsConnected && !Session.IsReadOnly;

    private void CursorReceived(CursorPacket packet) => App.Post(() =>
    {
        if (_closed.IsCancellationRequested) return;
        _cursorSet = true;
        UpdateSystemCursor();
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
        Invalidate();
        if (old != null) App.Post(old.Dispose);
    });

    private Node? CursorNode()
    {
        if (_cursor == null || !_inside) return null;
        var scale = Math.Min(1f, 26f / Math.Max(_cursor.Width, _cursor.Height));
        return new Image { Ref = _pointer, Source = ImageSource.FromBitmap(_cursor), Alt = "Cursor",
            Style = FormattableString.Invariant($"position:absolute;pointer-events:none;left:{_mouse.X-_hot.X*scale}px;top:{_mouse.Y-_hot.Y*scale}px;width:{_cursor.Width*scale}px;height:{_cursor.Height*scale}px") };
    }

    private (int X,int Y)? Map(Point p)
    {
        int w = Session.DesktopWidth, h = Session.DesktopHeight;
        if (w <= 0 || h <= 0 || _screen.Current is not { } element) return null;
        var box = element.GetBoundingClientRect();
        return DesktopViewport.Map(p.X - box.X, p.Y - box.Y, box.Width, box.Height,
            _frame?.Width ?? w, _frame?.Height ?? h, w, h);
    }

    private void UpdateSystemCursor()
    {
        var hide = _cursorSet && _inside && !_overBar && !_filesOpen && !_drag && window.IsActive;
        Helpers.MacCursor.SetSystemCursorHidden(hide);
        if (hide)
            App.Post(() =>
            {
                if (_closed.IsCancellationRequested) return;
                if (_cursorSet && _inside && !_overBar && !_filesOpen && !_drag && window.IsActive)
                    Helpers.MacCursor.SetSystemCursorHidden(true);
            });
    }

    private void Move(PointerEvent e)
    {
        _mouse = e.Position;
        _inside = true;
        if (!_drag) _overBar = false;
        UpdateSystemCursor();
        Sensor(_mouse.Y <= 10);
        if (_cursor != null)
        {
            if (_pointer.Current is { } pointer)
            {
                float scale = Math.Min(1f, 26f / Math.Max(_cursor.Width, _cursor.Height));
                pointer.SetStyleOverride("left", FormattableString.Invariant($"{_mouse.X - _hot.X * scale}px"));
                pointer.SetStyleOverride("top", FormattableString.Invariant($"{_mouse.Y - _hot.Y * scale}px"));
            }
            else Invalidate();
        }
        if (Writable && Map(e.Position) is { } p) Session.SendMouseMove(p.X,p.Y);
    }

    private void Pointer(PointerEvent e, bool down)
    {
        if (down) { _screen.Current?.Focus(); _screen.Current?.SetPointerCapture(e.PointerId); }
        else if (e.Buttons == PointerButtons.None) _screen.Current?.ReleasePointerCapture(e.PointerId);
        if (!Writable) return;
        Move(e);
        int button = e.Button switch
        {
            PointerButtons.Left => 1, PointerButtons.Middle => 2, PointerButtons.Right => 3,
            PointerButtons.X1 => 8, PointerButtons.X2 => 9, _ => 0
        };
        if (button != 0) Session.SendMouseButton(button, down);
    }

    private void Scroll(WheelEvent e)
    {
        if (!Writable || Map(e.Position) is not { } p) return;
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

    private void Release()
    {
        _held.Clear();
        if (Writable) Session.SendReleaseAll();
    }
}
