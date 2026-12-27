using VoxlClient.ViewModels;
using VoxlClient.Views;

namespace VoxlClient.Helpers;

internal static class MacMenus
{
    internal static void Install(NativeMenuBar bar, Window window, MainWindowViewModel vm)
    {
        if (!bar.IsSupported) return;
        var menu = new NativeMenu();
        string L(string zh, string en) => vm.Localization.IsChinese ? zh : en;
        NativeMenuItem Item(string zh, string en, Action click, string? gesture = null) =>
            new(L(zh, en), click) { Gesture = gesture, IsEnabled = !vm.IsDeviceDialogOpen };
        void Group(string zh, string en, params NativeMenuItem[] entries)
        {
            var items = new NativeMenu();
            foreach (var item in entries) items.Items.Add(item);
            menu.Items.Add(new NativeMenuItem(L(zh, en)) { Submenu = items });
        }
        void Standard(NativeMenuItemRole role, string zh, string en) =>
            menu.Items.Add(new NativeMenuItem(L(zh, en)) { Role = role });

        Standard(NativeMenuItemRole.About, "关于 VoxlClient", "About VoxlClient");
        Standard(NativeMenuItemRole.Services, "服务", "Services");
        Standard(NativeMenuItemRole.Hide, "隐藏 VoxlClient", "Hide VoxlClient");
        Standard(NativeMenuItemRole.HideOthers, "隐藏其他", "Hide Others");
        Standard(NativeMenuItemRole.ShowAll, "显示全部", "Show All");
        Standard(NativeMenuItemRole.Quit, "退出 VoxlClient", "Quit VoxlClient");
        void Settings() => vm.OpenSettingsCommand.Execute(null);
        menu.Items.Add(new NativeMenuItem(L("设置…", "Settings…"), Settings)
            { Role = NativeMenuItemRole.Preferences, Gesture = "Cmd+,", IsEnabled = !vm.IsDeviceDialogOpen });

        if (window.Content is SessionPage session)
        {
            Group("连接", "Connections",
                Item("设备", "Devices", session.ShowDevices),
                Item("请求关键帧", "Request Keyframe", session.RequestKeyframe, "Cmd+Shift+K"),
                Item("推送剪贴板到远程", "Push Clipboard to Remote", session.PushClipboard),
                Item("断开当前连接", "Disconnect Session", window.Close, "Cmd+W"));
            Group("视图", "View",
                Item("切换全屏", "Toggle Full Screen", session.Fullscreen, "Cmd+Ctrl+F"),
                Item("固定工具栏", "Toggle Toolbar Pin", session.TogglePin));
        }
        else
        {
            void Main(Action action)
            {
                App.Restore(App.Desktop.MainWindow!);
                action();
            }
            Group("连接", "Connections",
                Item("添加设备…", "Add Device…", () => Main(() => vm.OpenAddDeviceDialogCommand.Execute(null)), "Cmd+N"),
                Item("刷新", "Refresh", () => vm.RefreshDevicesCommand.Execute(null), "Cmd+R"));
            Group("视图", "View",
                Item("显示/隐藏边栏", "Toggle Sidebar", () => vm.ToggleSidebarCommand.Execute(null), "Cmd+Alt+S"),
                Item("缩略图视图", "Thumbnail View", () => vm.IsGridView = true, "Cmd+1"),
                Item("列表视图", "List View", () => vm.IsGridView = false, "Cmd+2"),
                Item("设置…", "Settings…", Settings));
        }
        Group("窗口", "Window", Item("最小化", "Minimize", () => window.Minimize(), "Cmd+M"),
            Item("缩放", "Zoom", () => window.ToggleMaximize()));
        Group("帮助", "Help",
            Item("检查更新…", "Check for Updates…", () => vm.CheckForUpdatesCommand.Execute(null)),
            Item("VoxlClient GitHub 主页", "VoxlClient on GitHub", () => _ = window.Platform.Launcher.LaunchUriAsync(new Uri("https://github.com/pengpercy/VoxlClient"))),
            Item("tembo/voxl 服务端项目", "tembo/voxl Server Project", () => _ = window.Platform.Launcher.LaunchUriAsync(new Uri("https://github.com/tembo/voxl"))));
        bar.Menu = menu;
    }
}
