using System.Runtime.InteropServices;

namespace VoxlClient.Helpers;

/// <summary>
/// Reads macOS system appearance directly from NSUserDefaults (AppleInterfaceStyle),
/// avoiding stale or pre-launch NSApp.effectiveAppearance values.
/// </summary>
internal static class MacAppearance
{
    private const string ObjcLib = "/usr/lib/libobjc.A.dylib";

    [DllImport(ObjcLib)]
    private static extern IntPtr objc_getClass(string name);

    [DllImport(ObjcLib)]
    private static extern IntPtr sel_registerName(string name);

    [DllImport(ObjcLib, EntryPoint = "objc_msgSend")]
    private static extern IntPtr Send(IntPtr receiver, IntPtr selector);

    [DllImport(ObjcLib, EntryPoint = "objc_msgSend")]
    private static extern IntPtr SendPtr(IntPtr receiver, IntPtr selector, IntPtr arg1);

    [DllImport(ObjcLib, EntryPoint = "objc_msgSend")]
    private static extern IntPtr SendUtf8(IntPtr receiver, IntPtr selector,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string arg1);

    internal static bool IsSystemDark()
    {
        if (!OperatingSystem.IsMacOS())
            return false;

        try
        {
            var nsUserDefaults = objc_getClass("NSUserDefaults");
            var nsString = objc_getClass("NSString");
            if (nsUserDefaults == IntPtr.Zero || nsString == IntPtr.Zero)
                return false;

            var defaults = Send(nsUserDefaults, sel_registerName("standardUserDefaults"));
            var key = SendUtf8(nsString, sel_registerName("stringWithUTF8String:"), "AppleInterfaceStyle");
            if (defaults == IntPtr.Zero || key == IntPtr.Zero)
                return false;

            var value = SendPtr(defaults, sel_registerName("stringForKey:"), key);
            if (value == IntPtr.Zero)
                return false;

            var utf8Ptr = Send(value, sel_registerName("UTF8String"));
            var style = utf8Ptr == IntPtr.Zero ? null : Marshal.PtrToStringUTF8(utf8Ptr);
            return string.Equals(style, "Dark", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }
}
