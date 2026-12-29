using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using VoxlClient.Core.Protocol;
using VoxlClient.Core.Storage;
using VoxlClient.Helpers;

namespace VoxlClient.ViewModels;

public partial class SessionWindowViewModel : ViewModelBase, IAsyncDisposable
{
    private readonly HostItemViewModel _host;
    private readonly UiLocalization _loc;
    private readonly Action<HostItemViewModel> _onSaveHostMeta;
    private string? _lastRemoteClipboard;

    public IRemoteSessionClient Session { get; }
    public HostItemViewModel Host => _host;
    public UiLocalization Localization => _loc;
    public ObservableCollection<DisplayInfo> Displays { get; } = [];

    [ObservableProperty]
    private string _sessionName;

    [ObservableProperty]
    private bool _autoResize;

    [ObservableProperty]
    private bool _isConnected;

    [ObservableProperty]
    private bool _isWaitingToRetry;

    [ObservableProperty]
    private string _status = "";

    [ObservableProperty]
    private string _frameRate = "";

    [ObservableProperty]
    private string _bitrate = "";

    [ObservableProperty]
    private string _decodeTime = "";

    [ObservableProperty]
    private bool _isHudPinned;

    [ObservableProperty]
    private bool _hasMultipleDisplays;

    [ObservableProperty]
    private DisplayInfo? _selectedDisplay;

    public string HudPinTooltip => IsHudPinned
        ? _loc.Text("UnpinHud", "取消固定工具栏（自动隐藏）")
        : _loc.Text("PinHud", "固定工具栏");

    public event Action<string>? RemoteClipboardArrived;
    public event Func<Task<string?>>? LocalClipboardTextRequested;
    public event Action? FullscreenToggleRequested;
    public event Action<bool>? HudPinChanged;
    public event Action? ShowDevicesRequested;
    public event Action? CloseWindowRequested;
    public event Func<string, bool>? CaptureThumbnailRequested;

    public SessionWindowViewModel(HostItemViewModel host, UiLocalization loc, Action<HostItemViewModel> onSaveHostMeta)
    {
        _host = host;
        _loc = loc;
        _onSaveHostMeta = onSaveHostMeta;
        _sessionName = host.Name;
        _autoResize = host.AutoResize;
        _status = loc.Text("Connect", "正在连接…");
        Session = host.Protocol switch
        {
            DesktopProtocol.Vnc => new VncSessionClient(),
            DesktopProtocol.Rdp => new RdpSessionClient(),
            _ => new VoxlSessionClient()
        };

        _loc.Changed += OnLanguageChanged;

        Session.StatusChanged += s => App.Post(() =>
        {
            Status = s;
            IsWaitingToRetry = s.Contains("自动重连", StringComparison.Ordinal)
                || s.Contains("连接失败", StringComparison.Ordinal)
                || s.Contains("连接异常", StringComparison.Ordinal)
                || s.Contains("连接超时", StringComparison.Ordinal)
                || s.Contains("未检测到", StringComparison.Ordinal)
                || s == "未连接";
        });
        Session.ConnectionStateChanged += connected => App.Post(() =>
        {
            IsConnected = connected;
            if (connected)
                IsWaitingToRetry = false;
            if (!connected)
            {
                HasMultipleDisplays = false;
                Displays.Clear();
            }
        });
        Session.HelloReceived += hello => App.Post(() =>
        {
            var osLabel = string.IsNullOrEmpty(hello.Os) ? "linux" : hello.Os;
            if (!string.Equals(_host.LastRemoteOs, osLabel, StringComparison.OrdinalIgnoreCase))
            {
                _host.LastRemoteOs = osLabel;
                _onSaveHostMeta(_host);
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
        Session.ClipboardTextReceived += text => App.Post(() =>
        {
            _lastRemoteClipboard = text;
            RemoteClipboardArrived?.Invoke(text);
        });
        Session.StatsUpdated += stats => App.Post(() =>
        {
            Bitrate = stats.Kbps >= 1000 ? $"{stats.Kbps / 1000.0:0.0} Mbps" : $"{stats.Kbps:0} kbps";
            FrameRate = $"{stats.Fps:0.0} FPS";
            DecodeTime = $"{stats.DecodeMs:0.0} ms";
        });
    }

    private void OnLanguageChanged()
    {
        OnPropertyChanged(nameof(HudPinTooltip));
    }

    partial void OnIsHudPinnedChanged(bool value)
    {
        OnPropertyChanged(nameof(HudPinTooltip));
        HudPinChanged?.Invoke(value);
    }

    partial void OnSelectedDisplayChanged(DisplayInfo? value)
    {
        if (value is not null && Session.IsConnected)
            Session.SendDisplay(value.Id);
    }

    public async Task StartAsync()
    {
        _host.LastConnectedAt = DateTimeOffset.Now;
        _onSaveHostMeta(_host);

        switch (Session)
        {
            case VncSessionClient vnc:
            {
                if (!RemoteEndpointResolver.TryResolveTcp(_host.Address, DesktopProtocol.Vnc, out var tcp, out var error) || tcp is null)
                {
                    Status = error ?? "VNC 地址无效";
                    return;
                }
                await vnc.StartAsync(tcp, _host.Password, _host.AutoReconnect);
                break;
            }
            case RdpSessionClient rdp:
            {
                if (!RemoteEndpointResolver.TryResolveTcp(_host.Address, DesktopProtocol.Rdp, out var tcp, out var error) || tcp is null)
                {
                    Status = error ?? "RDP 地址无效";
                    return;
                }
                await rdp.StartAsync(tcp, _host.Username, _host.Password, _host.Domain, _host.IgnoreTlsErrors, _host.AutoReconnect);
                break;
            }
            case VoxlSessionClient voxl:
            {
                if (!VoxlEndpointResolver.TryResolveCandidates(_host.Address, _host.Username, _host.Password, out var candidates, out var error))
                {
                    Status = error ?? "地址无效";
                    return;
                }
                await voxl.StartAsync(candidates, _host.AutoReconnect, _host.IgnoreTlsErrors);
                break;
            }
        }
    }

    public void SaveThumbnail()
    {
        if (CaptureThumbnailRequested is null)
            return;
        if (CaptureThumbnailRequested.Invoke(_host.ThumbnailPath))
            _host.ReloadThumbnail();
    }

    [RelayCommand]
    private void ShowDevices()
    {
        SaveThumbnail();
        ShowDevicesRequested?.Invoke();
    }

    [RelayCommand]
    private void Disconnect() => CloseWindowRequested?.Invoke();

    [RelayCommand]
    private void RetryNow()
    {
        IsWaitingToRetry = false;
        Session.RetryNow();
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

    public async ValueTask DisposeAsync()
    {
        _loc.Changed -= OnLanguageChanged;
        await Session.DisposeAsync();
    }
}
