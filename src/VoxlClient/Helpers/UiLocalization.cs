using System.Globalization;

namespace VoxlClient.Helpers;

public sealed class UiLocalization
{
    private static readonly Dictionary<string, string> English = Load("en");
    private static readonly Dictionary<string, string> Chinese = Load("zh");

    private static Dictionary<string, string> Load(string language)
    {
        using var reader = new StreamReader(typeof(UiLocalization).Assembly
            .GetManifestResourceStream($"VoxlClient.Styles.Strings.{language}.txt")!);
        var strings = new Dictionary<string, string>();
        while (reader.ReadLine() is { } line)
        {
            var pair = line.Split('=', 2);
            strings.Add(pair[0], pair[1].Replace("\\n", "\n"));
        }
        return strings;
    }

    public static bool DetectSystemIsChinese() =>
        CultureInfo.CurrentUICulture.Name.StartsWith("zh", StringComparison.OrdinalIgnoreCase);

    public bool IsChinese { get; private set; } = DetectSystemIsChinese();
    public event Action? Changed;
    public string Text(string key, string fallback) =>
        (IsChinese ? Chinese : English).GetValueOrDefault(key, fallback);

    public void Apply(bool chinese)
    {
        if (IsChinese == chinese) return;
        IsChinese = chinese;
        Changed?.Invoke();
    }
}
