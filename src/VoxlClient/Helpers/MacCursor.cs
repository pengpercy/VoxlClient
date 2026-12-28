using System.Runtime.InteropServices;

namespace VoxlClient.Helpers;

/// <summary>
/// Per-session AppKit remote cursor and shared drag feedback.
/// </summary>
internal sealed class MacCursor : IDisposable
{
    private const string ObjcLib = "/usr/lib/libobjc.A.dylib";
    private static bool _pushed;
    private static bool _openHandPushed;
    private IntPtr _cursor;

    [StructLayout(LayoutKind.Sequential)]
    private struct CGSize
    {
        public double Width, Height;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CGPoint
    {
        public double X, Y;
    }

    [DllImport(ObjcLib)]
    private static extern IntPtr objc_getClass(string name);

    [DllImport(ObjcLib)]
    private static extern IntPtr sel_registerName(string name);

    [DllImport(ObjcLib, EntryPoint = "objc_msgSend")]
    private static extern IntPtr Send(IntPtr receiver, IntPtr selector);

    [DllImport(ObjcLib, EntryPoint = "objc_msgSend")]
    private static extern IntPtr SendSize(IntPtr receiver, IntPtr selector, CGSize size);

    [DllImport(ObjcLib, EntryPoint = "objc_msgSend")]
    private static extern IntPtr SendImgPt(IntPtr receiver, IntPtr selector, IntPtr image, CGPoint hotSpot);

    [DllImport(ObjcLib, EntryPoint = "objc_msgSend")]
    private static extern void SendVoid(IntPtr receiver, IntPtr selector);

    [DllImport(ObjcLib, EntryPoint = "objc_msgSend")]
    private static extern CGPoint SendPoint(IntPtr receiver, IntPtr selector);

    [DllImport(ObjcLib, EntryPoint = "objc_msgSend")]
    private static extern CGPoint ConvertPoint(IntPtr receiver, IntPtr selector, CGPoint point, IntPtr fromView);

    // AppKit handles the title bar outside the content view. During a native window
    // drag there may be no further pointer events delivered to AwAUI.
    internal static bool IsInClientArea(Window window)
    {
        var handle = window.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        if (handle == IntPtr.Zero) return false;
        var view = Send(handle, Selectors.ContentView);
        if (view == IntPtr.Zero) return false;
        var location = SendPoint(handle, Selectors.MouseLocation);
        var local = ConvertPoint(view, Selectors.ConvertPoint, location, IntPtr.Zero);
        var size = window.ClientSize;
        return local.X >= 0 && local.X < size.Width && local.Y > 0 && local.Y <= size.Height;
    }

    private static class Selectors
    {
        internal static readonly IntPtr ContentView = sel_registerName("contentView");
        internal static readonly IntPtr MouseLocation = sel_registerName("mouseLocationOutsideOfEventStream");
        internal static readonly IntPtr ConvertPoint = sel_registerName("convertPoint:fromView:");
    }

    [DllImport(ObjcLib, EntryPoint = "objc_msgSend")]
    private static extern IntPtr SendData(IntPtr receiver, IntPtr selector, IntPtr bytes, nuint length);

    [DllImport(ObjcLib, EntryPoint = "objc_msgSend")]
    private static extern IntPtr SendObject(IntPtr receiver, IntPtr selector, IntPtr argument);

    [DllImport(ObjcLib, EntryPoint = "objc_msgSend")]
    private static extern void SetSize(IntPtr receiver, IntPtr selector, CGSize size);

    internal unsafe void Replace(AwAUI.Graphics.Bitmap? bitmap, Point hot)
    {
        var image = Send(objc_getClass("NSImage"), sel_registerName("alloc"));
        var spot = default(CGPoint);
        if (bitmap == null)
        {
            // An empty cursor packet explicitly requests a hidden pointer.
            image = SendSize(image, sel_registerName("initWithSize:"), new CGSize { Width = 1, Height = 1 });
        }
        else
        {
            var png = AwAUI.Imaging.PngCodec.Encode(bitmap);
            fixed (byte* bytes = png)
            {
                var data = SendData(objc_getClass("NSData"), sel_registerName("dataWithBytes:length:"),
                    (IntPtr)bytes, (nuint)png.Length);
                image = SendObject(image, sel_registerName("initWithData:"), data);
            }
            var scale = Math.Min(1d, 26d / Math.Max(bitmap.Width, bitmap.Height));
            SetSize(image, sel_registerName("setSize:"), new CGSize { Width = bitmap.Width * scale, Height = bitmap.Height * scale });
            spot.X = Math.Clamp(hot.X, 0, bitmap.Width - 1) * scale;
            spot.Y = Math.Clamp(hot.Y, 0, bitmap.Height - 1) * scale;
        }

        if (image == IntPtr.Zero) return;
        var next = SendImgPt(Send(objc_getClass("NSCursor"), sel_registerName("alloc")),
            sel_registerName("initWithImage:hotSpot:"), image, spot);
        SendVoid(image, sel_registerName("release"));
        if (next == IntPtr.Zero) return;

        // Never flash the arrow between two remote shapes. If AppKit has already
        // taken the pointer back, a late packet must not take it over again.
        var previous = _cursor;
        _cursor = next;
        if (previous == IntPtr.Zero) return;
        if (Send(objc_getClass("NSCursor"), sel_registerName("currentCursor")) == previous)
            SendVoid(next, sel_registerName("set"));
        SendVoid(previous, sel_registerName("release"));
    }

    internal void Apply(bool active)
    {
        if (_cursor == IntPtr.Zero) return;
        var cls = objc_getClass("NSCursor");
        var current = Send(cls, sel_registerName("currentCursor"));
        if (active && current != _cursor)
            SendVoid(_cursor, sel_registerName("set"));
        else if (!active && current == _cursor)
            SendVoid(Send(cls, sel_registerName("arrowCursor")), sel_registerName("set"));
    }

    public void Dispose()
    {
        if (_cursor == IntPtr.Zero) return;
        Apply(false);
        SendVoid(_cursor, sel_registerName("release"));
        _cursor = IntPtr.Zero;
    }

    public static void SetOpenHand(bool active)
    {
        if (!OperatingSystem.IsMacOS() || _openHandPushed == active)
            return;

        try
        {
            var nsCursor = objc_getClass("NSCursor");
            if (nsCursor == IntPtr.Zero)
                return;
            if (active)
            {
                var openHand = Send(nsCursor, sel_registerName("openHandCursor"));
                if (openHand == IntPtr.Zero)
                    return;
                Send(openHand, sel_registerName("push"));
                _openHandPushed = true;
            }
            else
            {
                _openHandPushed = false;
                Send(nsCursor, sel_registerName("pop"));
            }
        }
        catch
        {
        }
    }

    public static void PushClosedHand()
    {
        if (!OperatingSystem.IsMacOS() || _pushed)
            return;

        try
        {
            var nsCursor = objc_getClass("NSCursor");
            if (nsCursor == IntPtr.Zero)
                return;
            var closedHand = Send(nsCursor, sel_registerName("closedHandCursor"));
            if (closedHand == IntPtr.Zero)
                return;
            Send(closedHand, sel_registerName("push"));
            _pushed = true;
        }
        catch
        {
        }
    }

    public static void Pop()
    {
        if (!OperatingSystem.IsMacOS() || !_pushed)
            return;

        _pushed = false;
        try
        {
            var nsCursor = objc_getClass("NSCursor");
            if (nsCursor != IntPtr.Zero)
                Send(nsCursor, sel_registerName("pop"));
        }
        catch
        {
        }
    }
}
