using AwAUI.Desktop;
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

        if (SingleInstanceService.TryCreate(AppId, out var singleInstance))
        {
            App.SingleInstance = singleInstance;
        }
        else if (SingleInstanceService.NotifyExisting(AppId))
        {
            return;
        }

        using (singleInstance)
            AwAppBuilder.Create().Run<App>(args);
    }
}
