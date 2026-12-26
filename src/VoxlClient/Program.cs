using Avalonia;
using Avalonia.Media;
using VoxlClient.Helpers;
using VoxlClient.Services;

namespace VoxlClient;

sealed class Program
{
    private const string AppId = "VoxlClient";

    [STAThread]
    public static void Main(string[] args)
    {
        if (OperatingSystem.IsMacOS())
        {
            // Avoid .NET 11.0 Network.framework SafeDeleteNwContext SIGABRT (dotnet/runtime#136439, #139655; fixed in .NET 12.0).
            AppContext.SetSwitch("System.Net.Security.UseNetworkFramework", false);
        }

        // Single-instance check before BuildAvaloniaApp() (follows avalonia-12-desktop-chrome skill)
        if (SingleInstanceService.TryCreate(AppId, out var singleInstance))
        {
            App.SingleInstance = singleInstance;
        }
        else if (SingleInstanceService.NotifyExisting(AppId))
        {
            return;
        }

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp()
    {
        var builder = AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace()
            .With(new MacOSPlatformOptions
            {
                DisableDefaultApplicationMenuItems = false,
                DisableSetProcessName = true,
                DisableAvaloniaAppDelegate = false
            });

        if (OperatingSystem.IsLinux())
        {
            builder.With(new FontManagerOptions
            {
                DefaultFamilyName = "fonts:Inter#Inter",
                FontFallbacks =
                [
                    new FontFallback { FontFamily = new FontFamily("Noto Sans CJK SC") },
                    new FontFallback { FontFamily = new FontFamily("Source Han Sans SC") },
                    new FontFallback { FontFamily = new FontFamily("HarmonyOS Sans SC") },
                    new FontFallback { FontFamily = new FontFamily("MiSans") },
                    new FontFallback { FontFamily = new FontFamily("WenQuanYi Micro Hei") },
                    new FontFallback { FontFamily = new FontFamily("Noto Sans CJK TC") },
                ]
            });

#pragma warning disable AVALONIA_X11_CSD
            builder.With(new X11PlatformOptions
            {
                EnableDrawnDecorations = DesktopWindowChrome.LinuxButtonSide is not null,
                WmClass = "voxlclient"
            });
#pragma warning restore AVALONIA_X11_CSD
        }

        return builder;
    }
}
