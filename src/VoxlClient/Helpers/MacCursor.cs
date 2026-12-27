using System.Runtime.InteropServices;

namespace VoxlClient.Helpers;

/// <summary>
/// macOS native closed-hand cursor helper for drag feedback (AOT-safe objc_msgSend P/Invoke).
/// </summary>
public static class MacCursor
{
    private const string ObjcLib = "/usr/lib/libobjc.A.dylib";
    private static bool _pushed;

    [DllImport(ObjcLib)]
    private static extern IntPtr objc_getClass(string name);

    [DllImport(ObjcLib)]
    private static extern IntPtr sel_registerName(string name);

    [DllImport(ObjcLib, EntryPoint = "objc_msgSend")]
    private static extern IntPtr Send(IntPtr receiver, IntPtr selector);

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
