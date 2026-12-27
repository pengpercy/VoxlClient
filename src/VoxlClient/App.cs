global using AwAUI;
global using AwAUI.Platform;
global using AwAUI.UI;
using AwAUI.Imaging;
using AwAUI.Themes.Fluent;
using VoxlClient.Services;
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
        using var file = typeof(App).Assembly.GetManifestResourceStream("VoxlClient.Assets.app_icon.png")!;
        using var bytes = new MemoryStream();
        file.CopyTo(bytes);
        return PngCodec.Decode(bytes.ToArray());
    });

    internal static void Post(Action action) => _context?.Post(_ => action(), null);
    internal static Window CreateWindow(string title, double width, double height) =>
        new(new WindowOptions { Title = title, Size = new Size((float)width, (float)height), Icon = Icon.Value });

    public override void OnFrameworkInitializationCompleted()
    {
        var vm = new MainWindowViewModel();
        var settings = vm.Settings;
        var main = CreateWindow("VoxlClient", settings.WindowWidth >= 760 ? settings.WindowWidth : 1024,
            settings.WindowHeight >= 500 ? settings.WindowHeight : 680);
        main.MinWidth = 760;
        main.MinHeight = 500;
        main.Content = new Dashboard(vm, main);
        Desktop.MainWindow = main;
        Desktop.ShutdownMode = ShutdownMode.OnMainWindowClose;
        void ApplyTheme(Window window)
        {
            if (window.Host is { } host)
                FluentTheme.SetVariant(host.Root, (FluentThemeVariant)Math.Clamp(settings.Theme, 0, 2));
        }
        Desktop.WindowOpened += ApplyTheme;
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
