using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Chrome;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;
using VoxlClient.Helpers;
using VoxlClient.Services;
using VoxlClient.ViewModels;
using VoxlClient.Views;

namespace VoxlClient;

public partial class App : Application
{
    internal static SingleInstanceService? SingleInstance { get; set; }

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);

        // Zero hard-coded 2px Spacing and frame margins on WindowDrawnDecorations' PART_OverlayPanel
        // (avalonia-12-desktop-chrome skill §1)
        Control.LoadedEvent.AddClassHandler<Panel>((panel, _) =>
        {
            if (panel.Name == "PART_OverlayPanel" && panel.TemplatedParent is WindowDrawnDecorations)
            {
                if (panel is StackPanel sp)
                    sp.Spacing = 0;
                panel.Margin = default;
                if (panel.Parent is Control wrapper && wrapper.Name == "PART_OverlayWrapper")
                    wrapper.Margin = default;
            }
        });

        if (DesktopWindowChrome.LinuxButtonSide is { } side)
        {
            var key = side == CaptionButtonSide.Left ? "LinuxCaptionOnLeft" : "LinuxCaptionOnRight";
            Styles.Add((Styles)this.FindResource("LinuxWindowChromeStyles")!);
            Styles.Add(new Style(selector => selector.Is<Window>())
            {
                Setters = { new Setter(Window.WindowDecorationsThemeProperty, this.FindResource(key)) }
            });
        }
        else if (OperatingSystem.IsWindows())
        {
            Styles.Add((Styles)this.FindResource("WindowsCaptionStyles")!);
        }
    }

    public override void OnFrameworkInitializationCompleted()
    {
        DesktopWindowChrome.AttachLinuxWindowChrome();

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var localization = new UiLocalization(this);
            var vm = new MainWindowViewModel(localization);
            DataContext = vm;
            if (OperatingSystem.IsMacOS() && NativeMenu.GetMenu(this) is { } appMenu)
                MacMenuLocalization.AttachAppMenu(appMenu, localization);

            var mainWindow = new MainWindow
            {
                DataContext = vm
            };
            desktop.MainWindow = mainWindow;

            SingleInstance?.SetActivateHandler(() =>
            {
                if (mainWindow.WindowState == WindowState.Minimized)
                    mainWindow.WindowState = WindowState.Normal;
                if (!mainWindow.IsVisible)
                    mainWindow.Show();
                mainWindow.Activate();
            });

            desktop.ShutdownRequested += async (_, _) => await vm.DisposeAsync();
            desktop.Exit += (_, _) =>
            {
                SingleInstance?.Dispose();
                SingleInstance = null;
            };
        }

        base.OnFrameworkInitializationCompleted();
    }
}
