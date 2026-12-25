using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using VoxlClient.Core.Storage;

namespace VoxlClient.Helpers;

/// <summary>
/// Runtime Chinese / English localization manager (mirrors PostDesk UiLocalization),
/// defaulting to OS UI language and persisting user overrides locally.
/// </summary>
public sealed class UiLocalization
{
    private readonly ResourceDictionary? _english;
    private readonly ResourceDictionary? _chinese;
    private readonly string _langFilePath;
    private ResourceDictionary? _active;

    public UiLocalization(Application? application = null)
    {
        Application = application;
        _english = application?.Resources["EnglishStrings"] as ResourceDictionary;
        _chinese = application?.Resources["ChineseStrings"] as ResourceDictionary;
        _langFilePath = Path.Combine(
            Path.GetDirectoryName(HostStore.GetDefaultPath()) ?? ".",
            "language.txt");

        var initialIsChinese = LoadSavedIsChinese() ?? DetectSystemIsChinese();
        Apply(initialIsChinese, persist: false);
    }

    public static bool DetectSystemIsChinese() =>
        CultureInfo.CurrentUICulture.Name.StartsWith("zh", StringComparison.OrdinalIgnoreCase);

    private Application? Application { get; }
    public bool IsChinese { get; private set; }
    public event Action? Changed;

    public string Text(string key, string fallback) =>
        _active?.TryGetResource("Str_" + key, null, out var value) == true && value is string text ? text : fallback;

    public void Toggle() => Apply(!IsChinese, persist: true);

    public void Apply(bool chinese, bool persist = true)
    {
        var dictionary = chinese ? _chinese : _english;
        if (Application is { } application && dictionary is not null && !ReferenceEquals(dictionary, _active))
        {
            if (_active is not null) application.Resources.MergedDictionaries.Remove(_active);
            application.Resources.MergedDictionaries.Add(dictionary);
        }

        if (IsChinese == chinese && ReferenceEquals(_active, dictionary))
            return;

        _active = dictionary;
        IsChinese = chinese;

        if (persist)
            SaveIsChinese(chinese);

        Changed?.Invoke();
    }

    private bool? LoadSavedIsChinese()
    {
        try
        {
            if (!File.Exists(_langFilePath))
                return null;
            var val = File.ReadAllText(_langFilePath).Trim();
            if (val.Equals("zh", StringComparison.OrdinalIgnoreCase)) return true;
            if (val.Equals("en", StringComparison.OrdinalIgnoreCase)) return false;
        }
        catch { }
        return null;
    }

    private void SaveIsChinese(bool chinese)
    {
        try
        {
            var dir = Path.GetDirectoryName(_langFilePath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);
            File.WriteAllText(_langFilePath, chinese ? "zh" : "en");
        }
        catch { }
    }
}
