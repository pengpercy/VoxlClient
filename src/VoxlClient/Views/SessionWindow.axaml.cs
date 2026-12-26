using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using VoxlClient.Helpers;
using Avalonia.Media;
using Avalonia.Threading;
using VoxlClient.ViewModels;

namespace VoxlClient.Views;

public partial class SessionWindow : Window
{
    private const double HudTopSnapThreshold = 12;
    private readonly TranslateTransform _sessionHudDragTransform = new();
    private readonly TranslateTransform _sessionHudHideTransform = new();
    private readonly DispatcherTimer _hudHideTimer;
    private readonly DispatcherTimer _hudRevealTimer;
    private bool _isHudVisible = true;
    private bool _isPointerOverHud;
    private bool _isDraggingHud;
    private Point _hudDragStartPointer;
    private double _hudDragStartX;
    private double _hudDragStartY;
    private double _hudOffsetX;
    private double _hudOffsetY;
    private bool _disposed;

    private bool IsHudDockedTop => Math.Abs(_hudOffsetY) < 0.5;
    private double HudHiddenOffsetY => -(Math.Max(SessionHudPill.Bounds.Height, 36) + 12);

    public SessionWindowViewModel ViewModel { get; }

    public SessionWindow()
    {
        InitializeComponent();
        ViewModel = null!;
        _hudHideTimer = new DispatcherTimer();
        _hudRevealTimer = new DispatcherTimer();
    }

    public SessionWindow(SessionWindowViewModel viewModel)
    {
        InitializeComponent();
        ViewModel = viewModel;
        DataContext = viewModel;

        _sessionHudHideTransform.Transitions =
        [
            new DoubleTransition
            {
                Property = TranslateTransform.YProperty,
                Duration = TimeSpan.FromMilliseconds(420),
                Easing = new CubicEaseInOut()
            }
        ];
        SessionHudPill.RenderTransform = new TransformGroup
        {
            Children = [_sessionHudDragTransform, _sessionHudHideTransform]
        };
        SessionHudPill.SizeChanged += (_, _) => ApplyHudPosition(_hudOffsetX, _hudOffsetY);

        _hudHideTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.0) };
        _hudHideTimer.Tick += (_, _) =>
        {
            _hudHideTimer.Stop();
            if (!ViewModel.IsHudPinned && IsHudDockedTop && !_isPointerOverHud && !_isDraggingHud)
                SetHudVisible(false);
        };

        _hudRevealTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(650) };
        _hudRevealTimer.Tick += (_, _) =>
        {
            _hudRevealTimer.Stop();
            SetHudVisible(true);
        };

        viewModel.RemoteClipboardArrived += text =>
        {
            if (IsActive && !_disposed)
                _ = Clipboard?.SetTextAsync(text);
        };
        viewModel.LocalClipboardTextRequested += async () =>
            Clipboard is null ? null : await Clipboard.TryGetTextAsync();
        viewModel.FullscreenToggleRequested += ToggleFullscreenState;
        viewModel.HudPinChanged += OnHudPinChanged;
        viewModel.CloseWindowRequested += Close;
        viewModel.CaptureThumbnailRequested += path => RemoteSurface.TrySaveThumbnail(path);

        RemoteSurface.LocalClipboardTextRequested += async () =>
            Clipboard is null ? null : await Clipboard.TryGetTextAsync();

        var lastState = WindowState;
        PropertyChanged += (_, e) =>
        {
            if (e.Property != WindowStateProperty)
                return;
            var prev = lastState;
            lastState = WindowState;
            if (prev == WindowState.FullScreen || lastState == WindowState.FullScreen)
                ScheduleResizeAfterTransition();
        };
        Resized += (_, _) =>
        {
            ApplyHudPosition(_hudOffsetX, _hudOffsetY);
            RemoteSurface.RequestDynamicResize();
        };
        ScalingChanged += (_, _) => RemoteSurface.RequestDynamicResize(immediate: true);
        AddHandler(KeyDownEvent, OnWindowKeyDown, RoutingStrategies.Tunnel);
        Deactivated += (_, _) => viewModel.Session.SendReleaseAll();
        AttachMacNativeMenu(viewModel);

        Opened += (_, _) =>
        {
            SetHudVisible(true);
            if (!ViewModel.IsHudPinned)
            {
                _hudHideTimer.Interval = TimeSpan.FromSeconds(3.0);
                _hudHideTimer.Start();
            }
            _ = ViewModel.StartAsync();
        };

        Closing += (_, _) => viewModel.SaveThumbnail();
        Closed += async (_, _) =>
        {
            MacCursor.Pop();
            _hudHideTimer.Stop();
            _hudRevealTimer.Stop();
            ResetFilesPanel();
            if (!_disposed)
            {
                _disposed = true;
                RemoteSurface.Session = null;
                await ViewModel.DisposeAsync();
            }
        };

        InitializeFileTransfer(viewModel);
    }

    private void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.F11 || (OperatingSystem.IsMacOS() && e.Key == Key.F &&
            e.KeyModifiers == (KeyModifiers.Meta | KeyModifiers.Control)))
        {
            ToggleFullscreenState();
            e.Handled = true;
        }
    }

    private void AttachMacNativeMenu(SessionWindowViewModel vm)
    {
        if (!OperatingSystem.IsMacOS())
            return;

        var headers = new List<(NativeMenuItem Item, string Zh, string En)>();
        NativeMenuItem Item(string zh, string en, System.Windows.Input.ICommand? command = null, KeyGesture? gesture = null)
        {
            var item = new NativeMenuItem(vm.Localization.IsChinese ? zh : en) { Command = command, Gesture = gesture };
            headers.Add((item, zh, en));
            return item;
        }

        NativeMenuItem Group(string zh, string en, params NativeMenuItem[] items)
        {
            var menu = new NativeMenu();
            foreach (var item in items)
                menu.Items.Add(item);
            var group = Item(zh, en);
            group.Menu = menu;
            return group;
        }

        var root = new NativeMenu();
        root.Items.Add(Group("连接", "Connections",
            Item("设备", "Devices", vm.ShowDevicesCommand),
            Item("请求关键帧", "Request Keyframe", vm.RequestKeyframeCommand, new KeyGesture(Key.K, KeyModifiers.Meta | KeyModifiers.Shift)),
            Item("推送剪贴板到远程", "Push Clipboard to Remote", vm.PushClipboardCommand),
            Item("断开当前连接", "Disconnect Session", vm.DisconnectCommand, new KeyGesture(Key.W, KeyModifiers.Meta))));
        root.Items.Add(Group("视图", "View",
            Item("切换全屏", "Toggle Full Screen", vm.ToggleFullscreenCommand, new KeyGesture(Key.F, KeyModifiers.Meta | KeyModifiers.Control)),
            Item("固定工具栏", "Toggle Toolbar Pin", vm.ToggleHudPinCommand)));
        NativeMenu.SetMenu(this, root);
        void UpdateHeaders()
        {
            foreach (var (item, zh, en) in headers)
                item.Header = vm.Localization.IsChinese ? zh : en;
        }
        vm.Localization.Changed += UpdateHeaders;
        Closed += (_, _) => vm.Localization.Changed -= UpdateHeaders;
        MacMenuLocalization.AttachWindowMenu(this, vm.Localization);
    }

    private void ToggleFullscreenState()
    {
        WindowState = WindowState == WindowState.FullScreen
            ? WindowState.Normal
            : WindowState.FullScreen;
    }

    private void ScheduleResizeAfterTransition()
    {
        Dispatcher.UIThread.Post(() => RemoteSurface.RequestDynamicResize(immediate: true), DispatcherPriority.Background);
        _ = Task.Run(async () =>
        {
            await Task.Delay(420);
            Dispatcher.UIThread.Post(() =>
            {
                if (!_disposed)
                    RemoteSurface.RequestDynamicResize(immediate: true);
            }, DispatcherPriority.Background);
        });
    }

    private void OnHudPinChanged(bool isPinned)
    {
        if (isPinned)
        {
            _hudHideTimer.Stop();
            _hudRevealTimer.Stop();
            SetHudVisible(true);
        }
        else if (IsHudDockedTop && !_isPointerOverHud && !_isDraggingHud)
        {
            _hudHideTimer.Interval = TimeSpan.FromSeconds(2.0);
            _hudHideTimer.Start();
        }
    }

    private void SetHudVisible(bool visible)
    {
        _isHudVisible = visible;
        _sessionHudHideTransform.Y = visible ? 0 : HudHiddenOffsetY;
        SessionHudPill.Opacity = visible ? 1.0 : 0.0;
        SessionHudPill.IsHitTestVisible = visible;
    }

    private void ApplyHudPosition(double x, double y, bool snapToTop = false)
    {
        var rootW = SessionRoot.Bounds.Width;
        var rootH = SessionRoot.Bounds.Height;
        var pillW = SessionHudPill.Bounds.Width;
        var pillH = SessionHudPill.Bounds.Height;

        if (rootW > 0 && pillW > 0)
        {
            var maxOffsetX = Math.Max(0, (rootW - pillW) * 0.5);
            x = Math.Clamp(x, -maxOffsetX, maxOffsetX);
        }

        if (rootH > 0 && pillH > 0)
        {
            var maxOffsetY = Math.Max(0, rootH - pillH);
            y = Math.Clamp(y, 0, maxOffsetY);
        }
        else
        {
            y = Math.Max(0, y);
        }

        if (snapToTop && y <= HudTopSnapThreshold)
            y = 0;

        _hudOffsetX = x;
        _hudOffsetY = y;
        _sessionHudDragTransform.X = x;
        _sessionHudDragTransform.Y = y;

        var docked = IsHudDockedTop;
        SessionHudPill.CornerRadius = docked ? new CornerRadius(0, 0, 10, 10) : new CornerRadius(10);
        SessionHudPill.BorderThickness = docked ? new Thickness(1, 0, 1, 1) : new Thickness(1);
    }

    private static bool IsInteractiveHudSource(object? source)
    {
        if (source is not Visual visual)
            return false;

        foreach (var ancestor in visual.GetSelfAndVisualAncestors())
        {
            if (ancestor is Button or ComboBox or ComboBoxItem)
                return true;
        }

        return false;
    }

    private void OnHudSensorPointerEntered(object? sender, PointerEventArgs e)
    {
        if (_isHudVisible)
            return;
        _hudHideTimer.Stop();
        _hudRevealTimer.Start();
    }

    private void OnHudSensorPointerExited(object? sender, PointerEventArgs e)
    {
        _hudRevealTimer.Stop();
    }

    private void OnSessionHudPointerEntered(object? sender, PointerEventArgs e)
    {
        _isPointerOverHud = true;
        _hudHideTimer.Stop();
        _hudRevealTimer.Stop();
    }

    private void OnSessionHudPointerExited(object? sender, PointerEventArgs e)
    {
        _isPointerOverHud = false;
        if (!ViewModel.IsHudPinned && IsHudDockedTop && !_isDraggingHud)
        {
            _hudHideTimer.Interval = TimeSpan.FromSeconds(2.5);
            _hudHideTimer.Start();
        }
    }

    private void OnSessionHudPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(SessionRoot).Properties.IsLeftButtonPressed || IsInteractiveHudSource(e.Source))
            return;

        _isDraggingHud = true;
        _hudDragStartPointer = e.GetPosition(SessionRoot);
        _hudDragStartX = _hudOffsetX;
        _hudDragStartY = _hudOffsetY;
        _hudHideTimer.Stop();
        _hudRevealTimer.Stop();
        SetHudVisible(true);
        e.Pointer.Capture(SessionHudPill);
        MacCursor.PushClosedHand();
        e.Handled = true;
    }

    private void OnSessionHudPointerMoved(object? sender, PointerEventArgs e)
    {
        if (!_isDraggingHud)
            return;

        var current = e.GetPosition(SessionRoot);
        var nextX = _hudDragStartX + (current.X - _hudDragStartPointer.X);
        var nextY = _hudDragStartY + (current.Y - _hudDragStartPointer.Y);
        ApplyHudPosition(nextX, nextY, snapToTop: true);
        e.Handled = true;
    }

    private void OnSessionHudPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!_isDraggingHud)
            return;

        _isDraggingHud = false;
        MacCursor.Pop();
        e.Pointer.Capture(null);
        e.Handled = true;

        if (!ViewModel.IsHudPinned && IsHudDockedTop && !_isPointerOverHud)
        {
            _hudHideTimer.Interval = TimeSpan.FromSeconds(2.5);
            _hudHideTimer.Start();
        }
    }

    private void OnSessionHudPointerCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        if (!_isDraggingHud)
            return;

        _isDraggingHud = false;
        MacCursor.Pop();
        if (!ViewModel.IsHudPinned && IsHudDockedTop && !_isPointerOverHud)
        {
            _hudHideTimer.Interval = TimeSpan.FromSeconds(2.5);
            _hudHideTimer.Start();
        }
    }
}
