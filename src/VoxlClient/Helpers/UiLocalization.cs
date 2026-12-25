using System.Globalization;
using Avalonia;
using Avalonia.Controls;

namespace VoxlClient.Helpers;

/// <summary>
/// Runtime Chinese / English localization manager.
/// Always defaults to the operating system UI language: Chinese for zh* locales, English otherwise.
/// </summary>
public sealed class UiLocalization
{
    private readonly ResourceDictionary? _english;
    private readonly ResourceDictionary? _chinese;
    private ResourceDictionary? _active;

    public UiLocalization(Application? application = null)
    {
        Application = application;
        _english = application?.Resources["EnglishStrings"] as ResourceDictionary;
        _chinese = application?.Resources["ChineseStrings"] as ResourceDictionary;

        Apply(DetectSystemIsChinese());
    }

    public static bool DetectSystemIsChinese() =>
        CultureInfo.CurrentUICulture.Name.StartsWith("zh", StringComparison.OrdinalIgnoreCase);

    private Application? Application { get; }
    public bool IsChinese { get; private set; }
    public event Action? Changed;

    public string Text(string key, string fallback) =>
        _active?.TryGetResource("Str_" + key, null, out var value) == true && value is string text ? text : fallback;

    public void Toggle() => Apply(!IsChinese);

    public void Apply(bool chinese)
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
        Changed?.Invoke();
    }
}
