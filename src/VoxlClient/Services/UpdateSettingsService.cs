using System.Text.Json;
using System.Text.Json.Serialization;
using VoxlClient.Core.Storage;

namespace VoxlClient.Services;

public sealed class UpdateSettings
{
    public bool AutoInstallUpdates { get; set; }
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
            File.WriteAllText(_path, json);
        }
        catch { }
    }
}
