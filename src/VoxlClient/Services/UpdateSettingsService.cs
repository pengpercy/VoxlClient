using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using System.Text.Json.Serialization;
using VoxlClient.Core.Storage;

namespace VoxlClient.Services;

public sealed class UpdateSettings : ObservableObject
{
    private int _language = 0;
    public int Language { get => _language; set => SetProperty(ref _language, value); }

    private int _theme = 0;
    public int Theme { get => _theme; set => SetProperty(ref _theme, value); }

    private bool _startFullscreen = true;
    public bool StartFullscreen { get => _startFullscreen; set => SetProperty(ref _startFullscreen, value); }

    private bool _pinToolbar = false;
    public bool PinToolbar { get => _pinToolbar; set => SetProperty(ref _pinToolbar, value); }

    private bool _autoResize = true;
    public bool AutoResize { get => _autoResize; set => SetProperty(ref _autoResize, value); }

    private bool _reconnect = true;
    public bool Reconnect { get => _reconnect; set => SetProperty(ref _reconnect, value); }

    private bool _checkOnStartup = true;
    public bool CheckOnStartup { get => _checkOnStartup; set => SetProperty(ref _checkOnStartup, value); }

    private string _updateMirror = "";
    public string UpdateMirror { get => _updateMirror; set => SetProperty(ref _updateMirror, value); }

    private bool _autoInstallUpdates = false;
    public bool AutoInstallUpdates { get => _autoInstallUpdates; set => SetProperty(ref _autoInstallUpdates, value); }

    public double WindowWidth { get; set; }
    public double WindowHeight { get; set; }
    public string? SkipVersion { get; set; }
}

[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(UpdateSettings))]
public partial class UpdateSettingsJsonContext : JsonSerializerContext
{
}

public sealed class UpdateSettingsService
{
    private readonly string _path;

    public UpdateSettingsService()
    {
        var dir = Path.GetDirectoryName(HostStore.GetDefaultPath()) ?? ".";
        _path = Path.Combine(dir, "update_settings.json");
        Settings = Load();
        Settings.PropertyChanged += (_, _) => Save();
    }

    public UpdateSettings Settings { get; }

    private UpdateSettings Load()
    {
        try
        {
            if (File.Exists(_path))
            {
                var json = File.ReadAllText(_path);
                return JsonSerializer.Deserialize(json, UpdateSettingsJsonContext.Default.UpdateSettings) ?? new();
            }
        }
        catch { }
        return new();
    }

    public void Save()
    {
        try
        {
            var dir = Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);
            var json = JsonSerializer.Serialize(Settings, UpdateSettingsJsonContext.Default.UpdateSettings);
            File.WriteAllText(_path + ".tmp", json);
            File.Move(_path + ".tmp", _path, overwrite: true);
        }
        catch { }
    }
}
