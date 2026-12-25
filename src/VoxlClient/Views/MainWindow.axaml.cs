using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using VoxlClient.Helpers;
using VoxlClient.Services;
using VoxlClient.ViewModels;

namespace VoxlClient.Views;

public partial class MainWindow : Window
{
    private const double SidebarMinimumWidth = 160;
    private double _sidebarWidth = 212;
    private bool _sidebarAnimating;
    private bool _isClosing;
    private const double NavItemPitch = 35; // 32px height + 3px spacing
    private readonly TranslateTransform _navPillTransform = new() { Y = 35 }; // default = "设备" (index 1)
    private readonly TranslateTransform _gridViewTransform = new();
    private readonly TranslateTransform _listViewTransform = new();
    private readonly ScaleTransform _dialogScale = new(0.94, 0.94);
    private readonly TranslateTransform _dialogSlide = new(0, 10);
    private readonly Controls.SlideAnimation _sidebarMotion;
    private readonly Controls.SlideAnimation _viewModeMotion;
    private readonly Controls.SlideAnimation _dialogMotion;
    private readonly List<(NativeMenuItem Item, string Zh, string En)> _localizedMenuItems = [];
    private readonly UpdateSettingsService _updateSettings = new();
    private readonly Dictionary<string, SessionWindow> _openSessions = new(StringComparer.OrdinalIgnoreCase);
    private bool _nativeMenuAttached;
    private bool _autoUpdateCheckScheduled;

    public MainWindow()
    {
        InitializeComponent();
        AddHandler(PointerPressedEvent, OnWindowPointerPressedClearFocus, RoutingStrategies.Tunnel, handledEventsToo: true);
        DataContextChanged += OnDataContextChanged;
        KeyDown += OnWindowKeyDown;

        _navPillTransform.Transitions =
        [
            new DoubleTransition
            {
                Property = TranslateTransform.YProperty,
                Duration = TimeSpan.FromMilliseconds(200),
                Easing = new CubicEaseOut()
            }
        ];
        NavActivePill.RenderTransform = _navPillTransform;

        _sidebarMotion = new Controls.SlideAnimation(this, 220);
        _viewModeMotion = new Controls.SlideAnimation(this, 220);
        _dialogMotion = new Controls.SlideAnimation(this, 200);
        GridViewHost.RenderTransform = _gridViewTransform;
        ListViewHost.RenderTransform = _listViewTransform;
        DeviceDialogCard.RenderTransform = new TransformGroup { Children = [_dialogScale, _dialogSlide] };

        ApplyPlatformCaptionInsets();
        WindowsResizeFrame.Attach(this);
        MacTitleBarInsets.AttachTrafficLightsCentering(this, titleBarHeight: 48);

        if (OperatingSystem.IsMacOS())
        {
            Background = Brushes.Transparent;
            TransparencyLevelHint = [WindowTransparencyLevel.AcrylicBlur, WindowTransparencyLevel.Blur, WindowTransparencyLevel.None];
            PropertyChanged += (_, e) =>
            {
                if (e.Property == ActualTransparencyLevelProperty)
                    UpdateSidebarMaterial();
            };
            Opened += (_, _) => UpdateSidebarMaterial();
            ActualThemeVariantChanged += (_, _) => Dispatcher.UIThread.Post(UpdateSidebarMaterial, DispatcherPriority.Background);
        }

        SidebarHost.SizeChanged += (_, _) =>
        {
            if (!_sidebarAnimating && SidebarHost.IsVisible)
            {
                _sidebarWidth = SidebarHost.Bounds.Width;
                UpdateToolbarTitleOffset(_sidebarWidth);
            }
        };
        Closing += (_, e) =>
        {
            if (_openSessions.Count > 0 && e.CloseReason == WindowCloseReason.WindowClosing)
            {
                e.Cancel = true;
                Hide();
                return;
            }
            _isClosing = true;
        };
    }

    private void ApplyPlatformCaptionInsets()
    {
        var leftInset = DesktopWindowChrome.LeftCaptionInset;
        var rightInset = DesktopWindowChrome.RightCaptionInset;

        StationarySidebarToggle.Margin = new Thickness(leftInset, 10, 0, 0);
        ToolbarRightActions.Margin = new Thickness(0, 0, rightInset, 0);
        UpdateToolbarTitleOffset(_sidebarWidth);
    }

    private void UpdateToolbarTitleOffset(double currentSidebarWidth)
    {
        var toggleClearance = DesktopWindowChrome.LeftCaptionInset + 32 + 10;
        var offset = Math.Max(0, toggleClearance - currentSidebarWidth - 16);
        ToolbarTitleText.Margin = new Thickness(offset, 0, 0, 0);
    }

    private void OnWindowPointerPressedClearFocus(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;
        if (FocusManager?.GetFocusedElement() is not Visual focused)
            return;
        var focusedTextBox = focused as TextBox ?? focused.FindAncestorOfType<TextBox>();
        if (focusedTextBox is null)
            return;
        if (e.Source is Visual source && (source == focusedTextBox || source.FindAncestorOfType<TextBox>() == focusedTextBox))
            return;
        FocusManager.Focus(null);
    }

    private void UpdateSidebarMaterial()
    {
        var blur = ActualTransparencyLevel == WindowTransparencyLevel.Blur
            || ActualTransparencyLevel == WindowTransparencyLevel.AcrylicBlur;
        Classes.Set("nativeSidebar", blur && Glass.TryApplySidebarMaterial(this));
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm)
            return;

        vm.SidebarVisibilityChanged += SlideSidebar;
        vm.ActiveNavIndexChanged += idx => _navPillTransform.Y = idx * NavItemPitch;
        vm.ViewModeChanged += AnimateViewModeSwitch;
        vm.DeviceDialogVisibilityChanged += AnimateDeviceDialog;
        vm.CheckForUpdatesRequested += () => UpdateWindowService.CheckInteractively(_updateSettings, vm.Localization, this);
        vm.OpenSessionRequested += host => OpenSessionWindow(vm, host);

        Opened += (_, _) =>
        {
            if (_autoUpdateCheckScheduled) return;
            _autoUpdateCheckScheduled = true;
            _ = Task.Run(async () =>
            {
                await Task.Delay(2500);
                await Dispatcher.UIThread.InvokeAsync(() =>
                    UpdateWindowService.CheckAutomaticallyAsync(_updateSettings, vm.Localization, this));
            });
        };

        AttachMacNativeMenu(vm);
    }

    private void OpenSessionWindow(MainWindowViewModel mainVm, HostItemViewModel host)
    {
        if (_openSessions.TryGetValue(host.Id, out var existing))
        {
            if (existing.WindowState == WindowState.Minimized)
                existing.WindowState = WindowState.Normal;
            existing.Activate();
            return;
        }

        var sessionVm = new SessionWindowViewModel(host, mainVm.Localization, mainVm.SaveHostMetadata);
        var sessionWindow = new SessionWindow(sessionVm);
        _openSessions[host.Id] = sessionWindow;

        sessionVm.ShowDevicesRequested += BringMainWindowForward;
        sessionWindow.Closed += (_, _) =>
        {
            _openSessions.Remove(host.Id);
            BringMainWindowForward();
        };

        sessionWindow.Show();
    }

    internal void BringMainWindowForward()
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (_isClosing)
                return;
            if (!IsVisible)
                Show();
            if (WindowState == WindowState.Minimized)
                WindowState = WindowState.Normal;
            Activate();
        });
    }

    private void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && DataContext is MainWindowViewModel { IsDeviceDialogOpen: true } vm)
        {
            vm.CloseDeviceDialogCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void OnDeviceCardDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (sender is Control { DataContext: HostItemViewModel host } &&
            DataContext is MainWindowViewModel vm)
        {
            vm.ConnectHostCommand.Execute(host);
        }
    }

    private void OnConnectMenuClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: HostItemViewModel host } &&
            DataContext is MainWindowViewModel vm)
        {
            vm.ConnectHostCommand.Execute(host);
        }
    }

    private void OnEditMenuClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: HostItemViewModel host } &&
            DataContext is MainWindowViewModel vm)
        {
            vm.OpenEditDeviceDialogCommand.Execute(host);
        }
    }

    private void OnDeleteMenuClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: HostItemViewModel host } &&
            DataContext is MainWindowViewModel vm)
        {
            vm.DeleteHostCommand.Execute(host);
        }
    }

    private void OnFavoriteMenuClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: HostItemViewModel host } &&
            DataContext is MainWindowViewModel vm)
        {
            vm.ToggleFavoriteCommand.Execute(host);
        }
    }

    private void SlideSidebar(bool open)
    {
        var col = DashboardGrid.ColumnDefinitions[0];
        var startWidth = col.ActualWidth;
        var targetWidth = open ? _sidebarWidth : 0;
        _sidebarAnimating = true;
        SidebarSplitter.IsVisible = false;
        col.MinWidth = 0;
        SidebarHost.Width = _sidebarWidth;
        SidebarHost.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right;
        SidebarHost.IsVisible = true;

        _sidebarMotion.Start(progress =>
        {
            var current = Math.Max(0, startWidth + (targetWidth - startWidth) * progress);
            col.Width = new GridLength(current, GridUnitType.Pixel);
            UpdateToolbarTitleOffset(current);
            if (progress < 1)
                return;

            SidebarHost.IsVisible = open;
            SidebarHost.Width = double.NaN;
            SidebarHost.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch;
            col.MinWidth = open ? SidebarMinimumWidth : 0;
            SidebarSplitter.IsVisible = open;
            _sidebarAnimating = false;
        });
    }

    private void OnSidebarPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.Handled || e.Source is not Visual source)
            return;
        if (source is Button or TextBox || source.FindAncestorOfType<Button>() is not null ||
            source.FindAncestorOfType<TextBox>() is not null)
            return;
        OnTitleBarPointerPressed(sender, e);
    }

    private void AnimateViewModeSwitch(bool toGridView)
    {
        var incoming = toGridView ? GridViewHost : ListViewHost;
        var outgoing = toGridView ? ListViewHost : GridViewHost;
        var inTransform = toGridView ? _gridViewTransform : _listViewTransform;
        var outTransform = toGridView ? _listViewTransform : _gridViewTransform;

        incoming.IsVisible = true;
        incoming.IsHitTestVisible = true;
        outgoing.IsHitTestVisible = false;

        var startInOpacity = incoming.Opacity;
        var startOutOpacity = outgoing.Opacity;
        var startInY = toGridView ? -10.0 : 10.0;

        _viewModeMotion.Start(progress =>
        {
            incoming.Opacity = startInOpacity + (1.0 - startInOpacity) * progress;
            inTransform.Y = startInY * (1.0 - progress);

            outgoing.Opacity = startOutOpacity * (1.0 - progress);
            outTransform.Y = (toGridView ? 8.0 : -8.0) * progress;

            if (progress >= 1)
            {
                incoming.Opacity = 1;
                inTransform.Y = 0;
                outgoing.Opacity = 0;
                outTransform.Y = 0;
                outgoing.IsVisible = false;
            }
        });
    }

    private void AnimateDeviceDialog(bool open)
    {
        if (open)
        {
            DeviceDialogBackdrop.IsVisible = true;
            DeviceDialogBackdrop.IsHitTestVisible = true;
        }
        else
        {
            DeviceDialogBackdrop.IsHitTestVisible = false;
        }

        var startOpacity = DeviceDialogBackdrop.Opacity;
        var targetOpacity = open ? 1.0 : 0.0;
        var startScale = _dialogScale.ScaleX;
        var targetScale = open ? 1.0 : 0.94;
        var startY = _dialogSlide.Y;
        var targetY = open ? 0.0 : 10.0;

        _dialogMotion.Start(progress =>
        {
            var opacity = startOpacity + (targetOpacity - startOpacity) * progress;
            var scale = startScale + (targetScale - startScale) * progress;
            var y = startY + (targetY - startY) * progress;

            DeviceDialogBackdrop.Opacity = opacity;
            _dialogScale.ScaleX = scale;
            _dialogScale.ScaleY = scale;
            _dialogSlide.Y = y;

            if (progress >= 1 && !open)
                DeviceDialogBackdrop.IsVisible = false;
        });
    }

    private void OnEditButtonClick(object? sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is Control { DataContext: HostItemViewModel host } &&
            DataContext is MainWindowViewModel vm)
        {
            vm.OpenEditDeviceDialogCommand.Execute(host);
        }
    }

    private void OnDeleteButtonClick(object? sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is Control { DataContext: HostItemViewModel host } &&
            DataContext is MainWindowViewModel vm)
        {
            vm.DeleteHostCommand.Execute(host);
        }
    }

    private void OnDuplicateMenuClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: HostItemViewModel host } &&
            DataContext is MainWindowViewModel vm)
        {
            vm.DuplicateHostCommand.Execute(host);
        }
    }

    private void OnFavoriteButtonClick(object? sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is Control { DataContext: HostItemViewModel host } &&
            DataContext is MainWindowViewModel vm)
        {
            vm.ToggleFavoriteCommand.Execute(host);
        }
    }

    private void OnTitleBarPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.ClickCount == 1 &&
            WindowState != WindowState.FullScreen &&
            e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            BeginMoveDrag(e);
            e.Handled = true;
        }
    }

    private void AttachMacNativeMenu(MainWindowViewModel vm)
    {
        if (!OperatingSystem.IsMacOS() || _nativeMenuAttached)
            return;
        _nativeMenuAttached = true;

        NativeMenuItem MakeItem(string zh, string en, System.Windows.Input.ICommand? command = null, KeyGesture? gesture = null, EventHandler? onClick = null)
        {
            var item = new NativeMenuItem(vm.Localization.IsChinese ? zh : en)
            {
                Command = command,
                Gesture = gesture
            };
            if (onClick is not null)
                item.Click += onClick;
            _localizedMenuItems.Add((item, zh, en));
            return item;
        }

        NativeMenuItem MakeGroup(string zh, string en, params NativeMenuItemBase[] children)
        {
            var sub = new NativeMenu();
            foreach (var c in children)
                sub.Items.Add(c);
            var group = new NativeMenuItem(vm.Localization.IsChinese ? zh : en) { Menu = sub };
            _localizedMenuItems.Add((group, zh, en));
            return group;
        }

        var rootMenu = new NativeMenu();

        rootMenu.Items.Add(MakeGroup("连接", "Connections",
            MakeItem("添加设备...", "Add Device...", vm.OpenAddDeviceDialogCommand, new KeyGesture(Key.N, KeyModifiers.Meta)),
            MakeItem("刷新", "Refresh", vm.RefreshDevicesCommand, new KeyGesture(Key.R, KeyModifiers.Meta))
        ));

        rootMenu.Items.Add(MakeGroup("视图", "View",
            MakeItem("显示/隐藏边栏", "Toggle Sidebar", vm.ToggleSidebarCommand, new KeyGesture(Key.S, KeyModifiers.Meta | KeyModifiers.Alt)),
            new NativeMenuItemSeparator(),
            MakeItem("缩略图视图", "Thumbnail View", vm.SetGridViewCommand, new KeyGesture(Key.D1, KeyModifiers.Meta)),
            MakeItem("列表视图", "List View", vm.SetListViewCommand, new KeyGesture(Key.D2, KeyModifiers.Meta)),
            new NativeMenuItemSeparator(),
            MakeItem("切换语言 (中文 / English)", "Switch Language (中文 / English)", vm.ToggleLanguageCommand)
        ));

        rootMenu.Items.Add(MakeGroup("窗口", "Window",
            MakeItem("最小化", "Minimize", gesture: new KeyGesture(Key.M, KeyModifiers.Meta), onClick: (_, _) => WindowState = WindowState.Minimized),
            MakeItem("缩放", "Zoom", onClick: (_, _) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized)
        ));

        rootMenu.Items.Add(MakeGroup("帮助", "Help",
            MakeItem("检查更新...", "Check for Updates...", vm.CheckForUpdatesCommand),
            new NativeMenuItemSeparator(),
            MakeItem("VoxlClient GitHub 主页", "VoxlClient on GitHub", onClick: (_, _) =>
            {
                try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://github.com/pengpercy/VoxlClient") { UseShellExecute = true }); }
                catch { }
            }),
            MakeItem("tembo/voxl 服务端项目", "tembo/voxl Server Project", onClick: (_, _) =>
            {
                try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://github.com/tembo/voxl") { UseShellExecute = true }); }
                catch { }
            })
        ));

        NativeMenu.SetMenu(this, rootMenu);

        void UpdateHeaders()
        {
            var zh = vm.Localization.IsChinese;
            foreach (var (item, zhText, enText) in _localizedMenuItems)
                item.Header = zh ? zhText : enText;
        }

        vm.Localization.Changed += UpdateHeaders;
        MacMenuLocalization.AttachWindowMenu(this, vm.Localization);
    }
}
