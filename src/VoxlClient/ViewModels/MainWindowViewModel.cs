using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using VoxlClient.Core.Protocol;
using VoxlClient.Core.Storage;
using VoxlClient.Core.Video;
using VoxlClient.Helpers;

namespace VoxlClient.ViewModels;

public partial class MainWindowViewModel : ViewModelBase, IAsyncDisposable
{
    private readonly UiLocalization _loc;
    private readonly HostStore _hostStore = new();

    public UiLocalization Localization => _loc;
    private readonly List<HostItemViewModel> _allHosts = [];
    private HostItemViewModel? _editingHost;
    private HostItemViewModel? _activeSessionHost;
    private string? _lastRemoteClipboard;
    private bool _sortAscending = true;

    public VoxlSessionClient Session { get; } = new();
    public ObservableCollection<HostItemViewModel> VisibleHosts { get; } = [];
    public ObservableCollection<DisplayInfo> Displays { get; } = [];

    // Navigation & Dashboard state
    [ObservableProperty]
    private string _activeNav = "devices"; // favorites | devices | recent

    [ObservableProperty]
    private bool _isSidebarVisible = true;

    [ObservableProperty]
    private bool _isGroupExpanded = true;

    [ObservableProperty]
    private string _searchQuery = "";

    [ObservableProperty]
    private bool _isGridView = true;

    [ObservableProperty]
    private bool _isInSessionView;

    [ObservableProperty]
    private bool _hasVisibleHosts;

    // macOS Add / Edit Device Sheet state
    [ObservableProperty]
    private bool _isDeviceDialogOpen;

    [ObservableProperty]
    private string _deviceDialogTitle = "添加设备";

    [ObservableProperty]
    private string _deviceDialogConfirmLabel = "添加";

    [ObservableProperty]
    private int _dialogTabIndex; // 0 = 常规, 1 = 显示, 2 = 连接

    [ObservableProperty]
    private string _editAddress = "";

    [ObservableProperty]
    private string _editName = "";

    [ObservableProperty]
    private string _editUsername = "";

    [ObservableProperty]
    private string _editPassword = "";

    [ObservableProperty]
    private bool _editAutoResize = true;

    [ObservableProperty]
    private bool _editAutoReconnect = true;

    [ObservableProperty]
    private bool _editIgnoreTlsErrors = true;

    [ObservableProperty]
    private bool _editIsFavorite;

    [ObservableProperty]
    private string? _dialogError;

    // Active Session state
    [ObservableProperty]
    private string _activeSessionName = "Voxl 远程桌面";

    [ObservableProperty]
    private bool _activeAutoResize = true;

    [ObservableProperty]
    private bool _isConnected;

    [ObservableProperty]
    private string _status = "未连接";

    [ObservableProperty]
    private string _telemetryText = "0.0 FPS · 0 kbps";

    [ObservableProperty]
    private string _decoderBackend = NativeH264DecoderFactory.DescribeBackend();

    [ObservableProperty]
    private DisplayInfo? _selectedDisplay;

    [ObservableProperty]
    private bool _hasMultipleDisplays;

    [ObservableProperty]
    private bool _isHudPinned;

    public string HudPinTooltip => IsHudPinned
        ? _loc.Text("UnpinHud", "取消固定工具栏（自动隐藏）")
        : _loc.Text("PinHud", "固定工具栏");

    public bool IsFavoritesNav => ActiveNav == "favorites";
    public bool IsDevicesNav => ActiveNav == "devices";
    public bool IsRecentNav => ActiveNav == "recent";
    public bool IsListView => !IsGridView;
    public bool IsGeneralTab => DialogTabIndex == 0;
    public bool IsDisplayTab => DialogTabIndex == 1;
    public bool IsConnectionTab => DialogTabIndex == 2;
    public string GroupChevron => IsGroupExpanded ? "⌄" : "›";

    public string PageHeading => ActiveNav switch
    {
        "favorites" => _loc.Text("Favorites", "收藏夹"),
        "recent" => _loc.Text("Recent", "最近连接"),
        _ => _loc.Text("Devices", "设备")
    };

    public string GroupHeading => ActiveNav switch
    {
        "favorites" => _loc.Text("FavoriteDevices", "收藏的设备"),
        "recent" => _loc.Text("RecentDevices", "最近连接的设备"),
        _ => _loc.Text("SavedDevices", "保存的设备")
    };

    public string DecoderBackendLine => $"{_loc.Text("DecoderBackendPrefix", "解码后端：")}{DecoderBackend}";

    public event Action<string>? RemoteClipboardArrived;
    public event Func<Task<string?>>? LocalClipboardTextRequested;
    public event Action? FullscreenToggleRequested;
    public event Action? SessionEntered;
    public event Action? SessionExited;
    public event Action<bool>? HudPinChanged;
    public event Action<bool>? SidebarVisibilityChanged;
    public event Action<int>? ActiveNavIndexChanged;
    public event Action<bool>? ViewModeChanged;
    public event Action<bool>? DeviceDialogVisibilityChanged;
    public event Func<string, bool>? CaptureThumbnailRequested;
    public event Action? CheckForUpdatesRequested;

    public MainWindowViewModel(UiLocalization? localization = null)
    {
        _loc = localization ?? new UiLocalization();
        _loc.Changed += OnLanguageChanged;
        LoadHosts();

        Session.StatusChanged += status => Dispatcher.UIThread.Post(() => Status = status);
        Session.ConnectionStateChanged += connected => Dispatcher.UIThread.Post(() =>
        {
            IsConnected = connected;
            if (!connected)
            {
                HasMultipleDisplays = false;
                Displays.Clear();
            }
        });
        Session.HelloReceived += hello => Dispatcher.UIThread.Post(() =>
        {
            var osLabel = string.IsNullOrEmpty(hello.Os) ? "linux" : hello.Os;
            if (_activeSessionHost is not null && !string.Equals(_activeSessionHost.LastRemoteOs, osLabel, StringComparison.OrdinalIgnoreCase))
            {
                _activeSessionHost.LastRemoteOs = osLabel;
                PersistHosts();
            }

            Displays.Clear();
            if (hello.Displays?.Available is { Count: > 1 } list)
            {
                foreach (var d in list)
                    Displays.Add(d);
                SelectedDisplay = Displays.FirstOrDefault(d => d.Id == hello.Displays.Selected) ?? Displays[0];
                HasMultipleDisplays = true;
            }
            else
            {
                HasMultipleDisplays = false;
            }
        });
        Session.StatsUpdated += stats => Dispatcher.UIThread.Post(() =>
        {
            DecoderBackend = stats.DecoderName;
            var bitrate = stats.Kbps >= 1000
                ? $"{stats.Kbps / 1000.0:0.0} Mbps"
                : $"{stats.Kbps:0} kbps";
            TelemetryText = $"{stats.Fps:0.0} FPS · {bitrate} · {stats.DecodeMs:0.1} ms";
        });
        Session.ClipboardTextReceived += text => Dispatcher.UIThread.Post(() =>
        {
            _lastRemoteClipboard = text;
            RemoteClipboardArrived?.Invoke(text);
        });
    }

    partial void OnActiveNavChanged(string value)
    {
        OnPropertyChanged(nameof(IsFavoritesNav));
        OnPropertyChanged(nameof(IsDevicesNav));
        OnPropertyChanged(nameof(IsRecentNav));
        OnPropertyChanged(nameof(PageHeading));
        OnPropertyChanged(nameof(GroupHeading));
        RefreshVisibleHosts();
        var idx = value switch { "favorites" => 0, "recent" => 2, _ => 1 };
        ActiveNavIndexChanged?.Invoke(idx);
    }

    partial void OnIsSidebarVisibleChanged(bool value) => SidebarVisibilityChanged?.Invoke(value);
    partial void OnIsDeviceDialogOpenChanged(bool value) => DeviceDialogVisibilityChanged?.Invoke(value);

    partial void OnDialogTabIndexChanged(int value)
    {
        OnPropertyChanged(nameof(IsGeneralTab));
        OnPropertyChanged(nameof(IsDisplayTab));
        OnPropertyChanged(nameof(IsConnectionTab));
    }

    partial void OnIsGroupExpandedChanged(bool value) => OnPropertyChanged(nameof(GroupChevron));
    partial void OnIsHudPinnedChanged(bool value)
    {
        OnPropertyChanged(nameof(HudPinTooltip));
        HudPinChanged?.Invoke(value);
    }
    partial void OnSearchQueryChanged(string value) => RefreshVisibleHosts();
    partial void OnIsGridViewChanged(bool value)
    {
        OnPropertyChanged(nameof(IsListView));
        ViewModeChanged?.Invoke(value);
    }

    partial void OnSelectedDisplayChanged(DisplayInfo? value)
    {
        if (value is not null && Session.IsConnected)
            Session.SendDisplay(value.Id);
    }

    private void OnLanguageChanged()
    {
        OnPropertyChanged(nameof(PageHeading));
        OnPropertyChanged(nameof(GroupHeading));
        OnPropertyChanged(nameof(HudPinTooltip));
        OnPropertyChanged(nameof(DecoderBackendLine));
        DeviceDialogTitle = _editingHost is null
            ? _loc.Text("AddDevice", "添加设备")
            : _loc.Text("EditDevice", "编辑设备");
        DeviceDialogConfirmLabel = _editingHost is null
            ? _loc.Text("Add", "添加")
            : _loc.Text("Save", "保存");
        foreach (var h in _allHosts)
            h.RefreshLocalizedText();
    }

    partial void OnDecoderBackendChanged(string value) => OnPropertyChanged(nameof(DecoderBackendLine));

    [RelayCommand]
    private void ToggleLanguage() => _loc.Toggle();

    private void LoadHosts()
    {
        _allHosts.Clear();
        foreach (var profile in _hostStore.Load())
            _allHosts.Add(new HostItemViewModel(profile, _loc));
        RefreshVisibleHosts();
    }

    private void PersistHosts()
    {
        _hostStore.Save(_allHosts.Select(h => h.ToProfile()).ToList());
        RefreshVisibleHosts();
    }

    private void RefreshVisibleHosts()
    {
        IEnumerable<HostItemViewModel> query = _allHosts;

        if (ActiveNav == "favorites")
        {
            query = query.Where(h => h.IsFavorite);
        }
        else if (ActiveNav == "recent")
        {
            query = query.Where(h => h.LastConnectedAt.HasValue)
                .OrderByDescending(h => h.LastConnectedAt);
        }

        if (!string.IsNullOrWhiteSpace(SearchQuery))
        {
            var term = SearchQuery.Trim();
            query = query.Where(h =>
                h.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                h.Address.Contains(term, StringComparison.OrdinalIgnoreCase));
        }

        if (ActiveNav != "recent")
        {
            query = _sortAscending
                ? query.OrderBy(h => h.Name, StringComparer.OrdinalIgnoreCase)
                : query.OrderByDescending(h => h.Name, StringComparer.OrdinalIgnoreCase);
        }

        VisibleHosts.Clear();
        foreach (var item in query)
            VisibleHosts.Add(item);

        HasVisibleHosts = VisibleHosts.Count > 0;
    }

    [RelayCommand]
    private void SelectNav(string nav) => ActiveNav = nav;

    [RelayCommand]
    private void ToggleSidebar() => IsSidebarVisible = !IsSidebarVisible;

    [RelayCommand]
    private void ToggleGroupExpanded() => IsGroupExpanded = !IsGroupExpanded;

    [RelayCommand]
    private void SetGridView() => IsGridView = true;

    [RelayCommand]
    private void SetListView() => IsGridView = false;

    [RelayCommand]
    private void ToggleSortOrder()
    {
        _sortAscending = !_sortAscending;
        RefreshVisibleHosts();
    }

    [RelayCommand]
    private void RefreshDevices()
    {
        foreach (var h in _allHosts)
            h.ReloadThumbnail();
        RefreshVisibleHosts();
    }

    [RelayCommand]
    private void SelectDialogTab(string tab)
    {
        if (int.TryParse(tab, out var idx))
            DialogTabIndex = idx;
    }

    [RelayCommand]
    private void OpenAddDeviceDialog()
    {
        _editingHost = null;
        DeviceDialogTitle = _loc.Text("AddDevice", "添加设备");
        DeviceDialogConfirmLabel = _loc.Text("Add", "添加");
        DialogTabIndex = 0;
        EditAddress = "";
        EditName = "";
        EditUsername = "";
        EditPassword = "";
        EditAutoResize = true;
        EditAutoReconnect = true;
        EditIgnoreTlsErrors = true;
        EditIsFavorite = false;
        DialogError = null;
        IsDeviceDialogOpen = true;
    }

    [RelayCommand]
    private void OpenEditDeviceDialog(HostItemViewModel? host)
    {
        if (host is null)
            return;

        _editingHost = host;
        DeviceDialogTitle = _loc.Text("EditDevice", "编辑设备");
        DeviceDialogConfirmLabel = _loc.Text("Save", "保存");
        DialogTabIndex = 0;
        EditAddress = host.Address;
        EditName = host.Name;
        EditUsername = host.Username;
        EditPassword = host.Password;
        EditAutoResize = host.AutoResize;
        EditAutoReconnect = host.AutoReconnect;
        EditIgnoreTlsErrors = host.IgnoreTlsErrors;
        EditIsFavorite = host.IsFavorite;
        DialogError = null;
        IsDeviceDialogOpen = true;
    }

    [RelayCommand]
    private void CloseDeviceDialog()
    {
        IsDeviceDialogOpen = false;
        DialogError = null;
    }

    [RelayCommand]
    private void SaveDevice()
    {
        if (!VoxlEndpointResolver.TryResolveCandidates(EditAddress, EditUsername, EditPassword, out _, out var error))
        {
            DialogError = error ?? "主机地址无效";
            return;
        }

        var cleanAddress = EditAddress.Trim();
        var cleanName = string.IsNullOrWhiteSpace(EditName) ? cleanAddress : EditName.Trim();

        if (_editingHost is not null)
        {
            _editingHost.Name = cleanName;
            _editingHost.Address = cleanAddress;
            _editingHost.Username = EditUsername.Trim();
            _editingHost.Password = EditPassword;
            _editingHost.AutoResize = EditAutoResize;
            _editingHost.AutoReconnect = EditAutoReconnect;
            _editingHost.IgnoreTlsErrors = EditIgnoreTlsErrors;
            _editingHost.IsFavorite = EditIsFavorite;
        }
        else
        {
            _allHosts.Add(new HostItemViewModel(new HostProfile
            {
                Name = cleanName,
                Address = cleanAddress,
                Username = EditUsername.Trim(),
                Password = EditPassword,
                AutoResize = EditAutoResize,
                AutoReconnect = EditAutoReconnect,
                IgnoreTlsErrors = EditIgnoreTlsErrors,
                IsFavorite = EditIsFavorite
            }, _loc));
        }

        PersistHosts();
        IsDeviceDialogOpen = false;
        DialogError = null;
    }

    [RelayCommand]
    private void ToggleFavorite(HostItemViewModel? host)
    {
        if (host is null)
            return;
        host.IsFavorite = !host.IsFavorite;
        PersistHosts();
    }

    [RelayCommand]
    private void DuplicateHost(HostItemViewModel? host)
    {
        if (host is null)
            return;
        var copy = new HostProfile
        {
            Name = _loc.IsChinese ? $"{host.Name} 副本" : $"{host.Name} Copy",
            Address = host.Address,
            Username = host.Username,
            Password = host.Password,
            AutoResize = host.AutoResize,
            AutoReconnect = host.AutoReconnect,
            IgnoreTlsErrors = host.IgnoreTlsErrors,
            IsFavorite = false,
            LastRemoteOs = host.LastRemoteOs
        };
        _allHosts.Add(new HostItemViewModel(copy, _loc));
        PersistHosts();
    }

    [RelayCommand]
    private void DeleteHost(HostItemViewModel? host)
    {
        if (host is null)
            return;
        try
        {
            if (File.Exists(host.ThumbnailPath))
                File.Delete(host.ThumbnailPath);
        }
        catch { }

        _allHosts.Remove(host);
        PersistHosts();
    }

    [RelayCommand]
    private async Task ConnectHostAsync(HostItemViewModel? host)
    {
        if (host is null)
            return;

        if (!VoxlEndpointResolver.TryResolveCandidates(host.Address, host.Username, host.Password, out var candidates, out var error))
        {
            Status = error ?? "地址无效";
            return;
        }

        _activeSessionHost = host;
        ActiveSessionName = host.Name;
        ActiveAutoResize = host.AutoResize;
        host.LastConnectedAt = DateTimeOffset.Now;
        PersistHosts();

        IsInSessionView = true;
        SessionEntered?.Invoke();
        await Session.DisconnectAsync();
        await Session.StartAsync(candidates, host.AutoReconnect, host.IgnoreTlsErrors);
    }

    private void SaveActiveThumbnail()
    {
        if (_activeSessionHost is null || CaptureThumbnailRequested is null)
            return;

        if (CaptureThumbnailRequested.Invoke(_activeSessionHost.ThumbnailPath))
        {
            _activeSessionHost.ReloadThumbnail();
        }
    }

    [RelayCommand]
    private async Task BackToDevicesAsync()
    {
        SaveActiveThumbnail();
        IsInSessionView = false;
        SessionExited?.Invoke();
        await Session.DisconnectAsync();
    }

    [RelayCommand]
    private async Task DisconnectAsync()
    {
        SaveActiveThumbnail();
        await Session.DisconnectAsync();
        IsInSessionView = false;
        SessionExited?.Invoke();
    }

    [RelayCommand]
    private void ToggleHudPin() => IsHudPinned = !IsHudPinned;

    [RelayCommand]
    private void RequestKeyframe() => Session.RequestKeyframe();

    [RelayCommand]
    private async Task PushClipboardAsync()
    {
        if (!Session.IsConnected || LocalClipboardTextRequested is null)
            return;

        var text = await LocalClipboardTextRequested.Invoke();
        if (!string.IsNullOrEmpty(text) && text != _lastRemoteClipboard)
        {
            Session.SendClipboardText(text);
            Status = "已推送本地剪贴板到远程桌面";
        }
    }

    [RelayCommand]
    private void ToggleFullscreen() => FullscreenToggleRequested?.Invoke();

    [RelayCommand]
    private void CheckForUpdates() => CheckForUpdatesRequested?.Invoke();

    public async ValueTask DisposeAsync()
    {
        SaveActiveThumbnail();
        await Session.DisposeAsync();
    }
}
