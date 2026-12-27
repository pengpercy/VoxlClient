using System.Runtime.InteropServices;

namespace VoxlClient.Helpers;

/// <summary>
/// macOS native cursor helper for drag feedback and hiding the system cursor over the remote canvas (AOT-safe objc_msgSend P/Invoke).
/// </summary>
public static class MacCursor
{
    private const string ObjcLib = "/usr/lib/libobjc.A.dylib";
    private static bool _pushed;
    private static bool _openHandPushed;
    private static bool _hidden;
    private static IntPtr _invisibleCursor;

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

    private static IntPtr GetInvisibleCursor()
    {
        if (_invisibleCursor != IntPtr.Zero)
            return _invisibleCursor;

        var nsImage = objc_getClass("NSImage");
        var nsCursor = objc_getClass("NSCursor");
        if (nsImage == IntPtr.Zero || nsCursor == IntPtr.Zero)
            return IntPtr.Zero;

        var image = SendSize(Send(nsImage, sel_registerName("alloc")), sel_registerName("initWithSize:"), new CGSize { Width = 1, Height = 1 });
        if (image == IntPtr.Zero)
            return IntPtr.Zero;

        _invisibleCursor = SendImgPt(Send(nsCursor, sel_registerName("alloc")), sel_registerName("initWithImage:hotSpot:"), image, default);
        SendVoid(image, sel_registerName("release"));
        return _invisibleCursor;
    }

    public static void SetSystemCursorHidden(bool hidden)
    {
        if (!OperatingSystem.IsMacOS())
            return;

        try
        {
            if (hidden)
            {
                var cursor = GetInvisibleCursor();
                if (cursor != IntPtr.Zero)
                {
                    var nsCursor = objc_getClass("NSCursor");
                    if (nsCursor == IntPtr.Zero || Send(nsCursor, sel_registerName("currentCursor")) != cursor)
                        SendVoid(cursor, sel_registerName("set"));
                    _hidden = true;
                }
            }
            else if (_hidden)
            {
                _hidden = false;
                var nsCursor = objc_getClass("NSCursor");
                if (nsCursor != IntPtr.Zero)
                {
                    var arrow = Send(nsCursor, sel_registerName("arrowCursor"));
                    if (arrow != IntPtr.Zero)
                        SendVoid(arrow, sel_registerName("set"));
                }
            }
        }
        catch
        {
        }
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
