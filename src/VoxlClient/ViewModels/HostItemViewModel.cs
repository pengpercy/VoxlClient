using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using VoxlClient.Core.Storage;
using VoxlClient.Helpers;

namespace VoxlClient.ViewModels;

public partial class HostItemViewModel : ViewModelBase
{
    private readonly UiLocalization? _loc;
    public string Id { get; }

    [ObservableProperty]
    private string _name;

    [ObservableProperty]
    private string _address;

    [ObservableProperty]
    private string _username;

    [ObservableProperty]
    private string _password;

    [ObservableProperty]
    private bool _autoResize;

    [ObservableProperty]
    private bool _autoReconnect;

    [ObservableProperty]
    private bool _ignoreTlsErrors;

    [ObservableProperty]
    private bool _isFavorite;

    [ObservableProperty]
    private string? _lastRemoteOs;

    [ObservableProperty]
    private DateTimeOffset? _lastConnectedAt;

    [ObservableProperty]
    private Bitmap? _thumbnail;

    public bool HasThumbnail => Thumbnail is not null;

    public string ThumbnailPath => Path.Combine(
        Path.GetDirectoryName(HostStore.GetDefaultPath()) ?? ".",
        "thumbnails",
        $"{Id}.png");

    public string FavoriteMenuLabel => IsFavorite
        ? (_loc?.Text("RemoveFromFavorites", "取消收藏") ?? "取消收藏")
        : (_loc?.Text("AddToFavorites", "添加到收藏夹") ?? "添加到收藏夹");

    public string LastConnectedText => LastConnectedAt is { } dt
        ? (_loc is { IsChinese: false } ? $"Last connected {dt.LocalDateTime:MM-dd HH:mm}" : $"上次连接 {dt.LocalDateTime:MM-dd HH:mm}")
        : Address;

    public HostItemViewModel(HostProfile profile, UiLocalization? loc = null)
    {
        _loc = loc;
        Id = profile.Id;
        _name = profile.Name;
        _address = profile.Address;
        _username = profile.Username;
        _password = profile.Password;
        _autoResize = profile.AutoResize;
        _autoReconnect = profile.AutoReconnect;
        _ignoreTlsErrors = profile.IgnoreTlsErrors;
        _isFavorite = profile.IsFavorite;
        _lastRemoteOs = profile.LastRemoteOs;
        _lastConnectedAt = profile.LastConnectedAt;
        ReloadThumbnail();
    }

    public void ReloadThumbnail()
    {
        try
        {
            if (!File.Exists(ThumbnailPath))
            {
                Thumbnail?.Dispose();
                Thumbnail = null;
                return;
            }

            using var stream = File.OpenRead(ThumbnailPath);
            var old = Thumbnail;
            Thumbnail = new Bitmap(stream);
            old?.Dispose();
        }
        catch
        {
            Thumbnail = null;
        }
    }

    public void RefreshLocalizedText()
    {
        OnPropertyChanged(nameof(FavoriteMenuLabel));
        OnPropertyChanged(nameof(LastConnectedText));
    }

    partial void OnThumbnailChanged(Bitmap? value) => OnPropertyChanged(nameof(HasThumbnail));
    partial void OnIsFavoriteChanged(bool value) => OnPropertyChanged(nameof(FavoriteMenuLabel));
    partial void OnLastConnectedAtChanged(DateTimeOffset? value) => OnPropertyChanged(nameof(LastConnectedText));

    public HostProfile ToProfile() => new()
    {
        Id = Id,
        Name = Name,
        Address = Address,
        Username = Username,
        Password = Password,
        AutoResize = AutoResize,
        AutoReconnect = AutoReconnect,
        IgnoreTlsErrors = IgnoreTlsErrors,
        IsFavorite = IsFavorite,
        LastRemoteOs = LastRemoteOs,
        LastConnectedAt = LastConnectedAt
    };
}
