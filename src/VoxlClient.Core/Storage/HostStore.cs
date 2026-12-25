using System.Text.Json;
using VoxlClient.Core.Protocol;

namespace VoxlClient.Core.Storage;

public sealed class HostStore
{
    private readonly string _filePath;

    public HostStore(string? filePath = null)
    {
        _filePath = filePath ?? GetDefaultPath();
    }

    public string FilePath => _filePath;

    public static string GetDefaultPath()
    {
        var baseDir = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        if (string.IsNullOrWhiteSpace(baseDir))
        {
            baseDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                ".config");
        }

        return Path.Combine(baseDir, "VoxlClient", "hosts.json");
    }

    public List<HostProfile> Load()
    {
        try
        {
            if (!File.Exists(_filePath))
                return [];

            var json = File.ReadAllText(_filePath);
            return JsonSerializer.Deserialize(json, VoxlJsonContext.Default.ListHostProfile) ?? [];
        }
        catch
        {
            return [];
        }
    }

    public void Save(IReadOnlyList<HostProfile> hosts)
    {
        var dir = Path.GetDirectoryName(_filePath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        var list = hosts as List<HostProfile> ?? [.. hosts];
        var json = JsonSerializer.Serialize(list, VoxlJsonContext.Default.ListHostProfile);
        var tempPath = _filePath + ".tmp";
        File.WriteAllText(tempPath, json);
        File.Move(tempPath, _filePath, overwrite: true);
    }
}
