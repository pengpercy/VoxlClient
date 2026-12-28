global using AwAUI;
global using AwAUI.Platform;
global using AwAUI.UI;
using AwAUI.Imaging;
using AwAUI.Themes.Fluent;
using VoxlClient.Services;
using VoxlClient.Helpers;
using VoxlClient.ViewModels;
using VoxlClient.Views;

namespace VoxlClient;

public sealed class App : Application
{
    internal static SingleInstanceService? SingleInstance;
    internal static DesktopApplicationLifetime Desktop => (DesktopApplicationLifetime)Current!.Lifetime!;
    private static SynchronizationContext? _context;
    private static readonly Lazy<AwAUI.Graphics.Bitmap> Icon = new(() =>
    {
        var resource = OperatingSystem.IsMacOS()
            ? "VoxlClient.Assets.app_icon_macos.png"
            : "VoxlClient.Assets.app_icon.png";
        using var file = typeof(App).Assembly.GetManifestResourceStream(resource)!;
        using var bytes = new MemoryStream();
        file.CopyTo(bytes);
        return PngCodec.Decode(bytes.ToArray());
    });

    internal static void Post(Action action) => _context?.Post(_ => action(), null);
    internal static Window CreateWindow(string title, double width, double height, int caption = 0)
    {
        var window = new Window(new WindowOptions
        {
            Title = title, Size = new Size((float)width, (float)height), Icon = Icon.Value,
            StartupLocation = caption is 44 or 38 ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
            Decorations = caption == 0 ? WindowDecorations.System : WindowDecorations.ExtendClientArea,
            Backdrop = caption == 48 && OperatingSystem.IsMacOS() ? WindowBackdrop.Vibrancy : WindowBackdrop.None
        });
        if (caption > 0) MacTitleBarInsets.AttachTrafficLightsCentering(window, caption);
        return window;
    }

    public override void OnFrameworkInitializationCompleted()
    {
        var vm = new MainWindowViewModel();
        var settings = vm.Settings;
        var main = CreateWindow("VoxlClient", settings.WindowWidth >= 880 ? settings.WindowWidth : 1165,
            settings.WindowHeight >= 560 ? settings.WindowHeight : 815, 48);
        main.MinWidth = 880;
        main.MinHeight = 560;
        main.Content = new Dashboard(vm, main);
        Desktop.MainWindow = main;
        Desktop.ShutdownMode = ShutdownMode.OnMainWindowClose;
        void ApplyTheme(Window window)
        {
            if (window.Host is { } host)
                FluentTheme.SetVariant(host.Root, (FluentThemeVariant)Math.Clamp(settings.Theme, 0, 2));
        }
        Desktop.WindowOpened += ApplyTheme;
        if (OperatingSystem.IsMacOS())
        {
            void RefreshMenu() => MacMenus.Install(Platform.MenuBar, Desktop.ActiveWindow ?? main, vm);
            Desktop.ActiveWindowChanged += _ => RefreshMenu();
            vm.Localization.Changed += RefreshMenu;
            vm.DeviceDialogVisibilityChanged += _ => RefreshMenu();
            main.Opened += _ => RefreshMenu();
        }
        settings.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(settings.Theme))
                foreach (var window in Desktop.Windows) ApplyTheme(window);
        };
        main.Opened += window =>
        {
            _context = window.Host!.SynchronizationContext ?? window.Host.EnableSynchronizationContext();
            SingleInstance?.SetActivateHandler(() => Restore(window));
            if (settings.CheckOnStartup)
                _ = UpdateWindowService.CheckAutomaticallyAsync(vm.Preferences, vm.Localization, window);
        };
        var sessions = new Dictionary<string, Window>(StringComparer.OrdinalIgnoreCase);
        main.ClosingRequested += e =>
        {
            if (e.IsProgrammatic || sessions.Count == 0) return;
            e.Cancel = true;
            main.Hide();
        };
        main.Closing += () =>
        {
            if (main.WindowState == WindowState.Normal)
            {
                settings.WindowWidth = main.ClientSize.Width;
                settings.WindowHeight = main.ClientSize.Height;
                vm.Preferences.Save();
            }
            return true;
        };
        vm.OpenSessionRequested += host =>
        {
            if (sessions.TryGetValue(host.Id, out var existing))
            {
                Restore(existing);
                return;
            }
            var session = SessionPage.Open(vm, host, main);
            sessions.Add(host.Id, session);
            session.Closed += _ =>
            {
                sessions.Remove(host.Id);
                Post(() => { if (!main.IsClosed) Restore(main); });
            };
        };
        vm.CheckForUpdatesRequested += () => UpdateWindowService.CheckInteractively(vm.Preferences, vm.Localization, main);
    }

    internal static void Restore(Window window)
    {
        if (!window.IsVisible) window.Show();
        if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
        window.BringToFront();
        window.Activate();
    }
}
