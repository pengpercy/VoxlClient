using System.Runtime.InteropServices;
using Avalonia.Controls;

namespace VoxlClient.Helpers;

/// <summary>
/// macOS 原生侧边栏磨砂材质（NSVisualEffectMaterialSidebar，参考 PostDesk Glass.cs）。
/// </summary>
public static class Glass
{
    private const string ObjcLib = "/usr/lib/libobjc.A.dylib";

    [DllImport(ObjcLib)]
    private static extern IntPtr objc_getClass(string name);

    [DllImport(ObjcLib)]
    private static extern IntPtr sel_registerName(string name);

    [DllImport(ObjcLib, EntryPoint = "objc_msgSend")]
    private static extern IntPtr Send(IntPtr receiver, IntPtr selector);

    [DllImport(ObjcLib, EntryPoint = "objc_msgSend")]
    private static extern void SendNint(IntPtr receiver, IntPtr selector, nint arg);

    [DllImport(ObjcLib, EntryPoint = "objc_msgSend")]
    private static extern IntPtr SendIndex(IntPtr receiver, IntPtr selector, nuint index);

    [DllImport(ObjcLib, EntryPoint = "objc_msgSend")]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool SendBoolResult(IntPtr receiver, IntPtr selector, IntPtr arg);

    private static IntPtr Sel(string name) => sel_registerName(name);

    public static bool TryApplySidebarMaterial(Window window)
    {
        if (!OperatingSystem.IsMacOS() || window.TryGetPlatformHandle()?.Handle is not { } handle || handle == IntPtr.Zero)
            return false;

        try
        {
            var content = Send(handle, Sel("contentView"));
            if (content == IntPtr.Zero) return false;
            var effectClass = objc_getClass("NSVisualEffectView");
            var subviews = Send(content, Sel("subviews"));
            var count = (nint)Send(subviews, Sel("count"));
            var applied = false;
            for (nuint i = 0; i < (nuint)count; i++)
            {
                var view = SendIndex(subviews, Sel("objectAtIndex:"), i);
                if (SendBoolResult(view, Sel("isKindOfClass:"), effectClass))
                {
                    SendNint(view, Sel("setMaterial:"), 7); // NSVisualEffectMaterialSidebar
                    applied = true;
                }
            }
            return applied;
        }
        catch
        {
            return false;
        }
    }
}
