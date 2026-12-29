using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using VoxlClient.Core.Protocol;
using VoxlClient.Core.Storage;
using VoxlClient.Core.Video;
using VoxlClient.Helpers;
using VoxlClient.Services;

namespace VoxlClient.ViewModels;

public partial class MainWindowViewModel : ViewModelBase
{
    private readonly UiLocalization _loc;
    private readonly HostStore _hostStore = new();

    public UpdateSettingsService Preferences { get; } = new();
    public UpdateSettings Settings => Preferences.Settings;
    public bool CanAutoInstall => !OperatingSystem.IsLinux() || UpdateApplier.IsLinuxAppImage;
    public string Version => "VoxlClient " + AppVersionProvider.GetCurrentVersion();
    private readonly Stack<string> _history = new();

    public UiLocalization Localization => _loc;
    private readonly List<HostItemViewModel> _allHosts = [];
    private HostItemViewModel? _editingHost;
    private bool _sortAscending = true;

    public ObservableCollection<HostItemViewModel> VisibleHosts { get; } = [];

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
    private DesktopProtocol _editProtocol = DesktopProtocol.Voxl;

    [ObservableProperty]
    private string _editAddress = "";

    [ObservableProperty]
    private string _editName = "";

    [ObservableProperty]
    private string _editUsername = "";

    [ObservableProperty]
    private string _editPassword = "";

    [ObservableProperty]
    private string _editDomain = "";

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

    public string DecoderBackendLine => EditProtocol switch
    {
        DesktopProtocol.Vnc => $"{_loc.Text("DecoderBackendPrefix", "解码后端：")}{(_loc.IsChinese ? "" : " ")}RFB 3.3 / 3.8 (内置纯托管)",
        DesktopProtocol.Rdp => $"{_loc.Text("DecoderBackendPrefix", "解码后端：")}{(_loc.IsChinese ? "" : " ")}{RdpSessionClient.DescribeBackend()}",
        _ => $"{_loc.Text("DecoderBackendPrefix", "解码后端：")}{(_loc.IsChinese ? "" : " ")}{NativeH264DecoderFactory.DescribeBackend()}"
    };

    public string AddressPlaceholder => EditProtocol switch
    {
        DesktopProtocol.Vnc => _loc.Text("VncAddressPlaceholder", "host:5900 或 vnc://host:5900"),
        DesktopProtocol.Rdp => _loc.Text("RdpAddressPlaceholder", "host:3389 或 rdp://host:3389"),
        _ => _loc.Text("HostAddressPlaceholder", "主机名或 IP 地址")
    };

    partial void OnEditProtocolChanged(DesktopProtocol value)
    {
        OnPropertyChanged(nameof(DecoderBackendLine));
        OnPropertyChanged(nameof(AddressPlaceholder));
    }

    public event Action<bool>? SidebarVisibilityChanged;
    public event Action<int>? ActiveNavIndexChanged;
    public event Action<bool>? ViewModeChanged;
    public event Action<bool>? DeviceDialogVisibilityChanged;
    public event Action? CheckForUpdatesRequested;
    public event Action<HostItemViewModel>? OpenSessionRequested;

    public MainWindowViewModel(UiLocalization? localization = null)
    {
        _loc = localization ?? new UiLocalization();
        _loc.Changed += OnLanguageChanged;
        ApplyAppearance();
        Settings.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(Settings.Language) or nameof(Settings.Theme))
                ApplyAppearance();
        };
        LoadHosts();
    }

    private void ApplyAppearance()
    {
        _loc.Apply(Settings.Language switch { 1 => true, 2 => false, _ => UiLocalization.DetectSystemIsChinese() });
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
    partial void OnSearchQueryChanged(string value) => RefreshVisibleHosts();
    partial void OnIsGridViewChanged(bool value)
    {
        OnPropertyChanged(nameof(IsListView));
        ViewModeChanged?.Invoke(value);
    }

    private void OnLanguageChanged()
    {
        OnPropertyChanged(nameof(PageHeading));
        OnPropertyChanged(nameof(GroupHeading));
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

    public event Action? SettingsRequested;

    [RelayCommand]
    private void OpenSettings() => SettingsRequested?.Invoke();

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
    private void SelectNav(string nav)
    {
        if (ActiveNav == nav) return;
        _history.Push(ActiveNav);
        ActiveNav = nav;
        GoBackCommand.NotifyCanExecuteChanged();
    }

    private bool CanGoBack => _history.Count > 0;

    [RelayCommand(CanExecute = nameof(CanGoBack))]
    private void GoBack()
    {
        if (_history.TryPop(out var previous))
            ActiveNav = previous;
        GoBackCommand.NotifyCanExecuteChanged();
    }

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
        EditProtocol = DesktopProtocol.Voxl;
        EditAddress = "";
        EditName = "";
        EditUsername = "";
        EditPassword = "";
        EditDomain = "";
        EditAutoResize = Settings.AutoResize;
        EditAutoReconnect = Settings.Reconnect;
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
        EditProtocol = host.Protocol;
        EditAddress = host.Address;
        EditName = host.Name;
        EditUsername = host.Username;
        EditPassword = host.Password;
        EditDomain = host.Domain;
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
        string? error;
        if (EditProtocol == DesktopProtocol.Voxl)
        {
            if (!VoxlEndpointResolver.TryResolveCandidates(EditAddress, EditUsername, EditPassword, out _, out error))
            {
                DialogError = error ?? "主机地址无效";
                return;
            }
        }
        else
        {
            if (!RemoteEndpointResolver.TryResolveTcp(EditAddress, EditProtocol, out _, out error))
            {
                DialogError = error ?? "主机地址无效";
                return;
            }
        }

        var cleanAddress = EditAddress.Trim();
        var cleanName = string.IsNullOrWhiteSpace(EditName) ? cleanAddress : EditName.Trim();

        if (_editingHost is not null)
        {
            _editingHost.Name = cleanName;
            _editingHost.Protocol = EditProtocol;
            _editingHost.Address = cleanAddress;
            _editingHost.Username = EditUsername.Trim();
            _editingHost.Password = EditPassword;
            _editingHost.Domain = EditDomain.Trim();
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
                Protocol = EditProtocol,
                Address = cleanAddress,
                Username = EditUsername.Trim(),
                Password = EditPassword,
                Domain = EditDomain.Trim(),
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
            Protocol = host.Protocol,
            Address = host.Address,
            Username = host.Username,
            Password = host.Password,
            Domain = host.Domain,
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
    private void ConnectHost(HostItemViewModel? host)
    {
        if (host is null)
            return;

        OpenSessionRequested?.Invoke(host);
    }

    public void SaveHostMetadata(HostItemViewModel host) => PersistHosts();

    [RelayCommand]
    private void CheckForUpdates() => CheckForUpdatesRequested?.Invoke();
}
