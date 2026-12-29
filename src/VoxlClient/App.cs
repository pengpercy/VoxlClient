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
    private static readonly Dictionary<string, Window> Sessions = new(StringComparer.OrdinalIgnoreCase);
    private static SynchronizationContext? _context;

    internal static bool IsSessionOpen(string hostId) => Sessions.ContainsKey(hostId);
    internal static void CloseSession(string hostId)
    {
        if (Sessions.TryGetValue(hostId, out var session) && !session.IsClosed)
            session.Close();
    }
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
            Backdrop = caption == 48 && OperatingSystem.IsMacOS() ? WindowBackdrop.Vibrancy : WindowBackdrop.None,
            TransparentBackground = caption > 0 && OperatingSystem.IsLinux()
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
            var theme = Math.Clamp(settings.Theme, 0, 2);
            if (OperatingSystem.IsMacOS())
            {
                // When following system, resolve AppleInterfaceStyle explicitly because
                // NSApp.effectiveAppearance can report Aqua during startup or with vibrancy.
                var effective = theme == 0
                    ? (MacAppearance.IsSystemDark() ? 2 : 1)
                    : theme;
                window.Theme = (WindowTheme)effective;
                if (window.Host is { } macHost)
                    FluentTheme.SetVariant(macHost.Root, (FluentThemeVariant)effective);
                // Changing NSWindow.appearance causes AppKit to re-layout NSTitlebarContainerView
                // and reset traffic-light Y coordinates; recenter immediately and after layout.
                MacTitleBarInsets.RecenterTrafficLights(window);
                Post(() => MacTitleBarInsets.RecenterTrafficLights(window));
                _ = Task.Delay(80).ContinueWith(_ => Post(() => MacTitleBarInsets.RecenterTrafficLights(window)));
                return;
            }
            if (window.Host is { } host)
                FluentTheme.SetVariant(host.Root, (FluentThemeVariant)theme);
        }
        Desktop.WindowOpened += ApplyTheme;
        if (OperatingSystem.IsMacOS())
        {
            Desktop.ActiveWindowChanged += w =>
            {
                if (w != null && settings.Theme == 0) ApplyTheme(w);
            };
        }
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
        main.ClosingRequested += e =>
        {
            if (e.IsProgrammatic || Sessions.Count == 0) return;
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
            if (Sessions.TryGetValue(host.Id, out var existing))
            {
                Restore(existing);
                return;
            }
            var session = SessionPage.Open(vm, host, main);
            Sessions.Add(host.Id, session);
            session.Closed += _ =>
            {
                Sessions.Remove(host.Id);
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
