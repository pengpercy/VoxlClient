using System.ComponentModel;
using VoxlClient.Helpers;
using Button = AwAUI.Controls.Button;
using AwAUI.Controls;

namespace VoxlClient.Views;

internal abstract partial class Page(UiLocalization language, params INotifyPropertyChanged[] sources) : AwAUI.UI.Component
{
    protected string T(string key) => language.Text(key, key);
    private void Changed(object? sender, PropertyChangedEventArgs e) => Invalidate();
    protected override void OnMount()
    {
        language.Changed += Invalidate;
        foreach (var source in sources) source.PropertyChanged += Changed;
    }
    protected override void OnUnmount()
    {
        language.Changed -= Invalidate;
        foreach (var source in sources) source.PropertyChanged -= Changed;
    }

    protected static Div Box(string css, params Node?[] children) =>
        new() { Class = css, Children = new NodeList(children.AsSpan()) };
    protected static Div Label(string text, string css = "") => Box(css, new Text(text));
    protected static Button Btn(string text, Action click, bool accent = false) =>
        new() { Class = accent ? "primary" : "action", OnClick = _ => click(), Children = [new Text(text)] };
    protected static AwAUI.UI.Svg Icon(AwAUI.Svg.SvgDocument icon, int size = 17) =>
        new(icon) { Width = size, Height = size, Style = "pointer-events:none" };

    protected static Button IconButton(AwAUI.Svg.SvgDocument icon, string label, Action click, bool active = false) =>
        new() { Class = active ? "icon selected" : "icon", AriaLabel = label,
            Children = [Icon(icon)], OnClick = e => { e.StopPropagation(); click(); } };

    protected static CheckBox Check(string text, bool value, Action<bool> change) =>
        new() { IsChecked = value, IsCheckedChanged = x => change(x == true), Children = [new Text(text)] };
    protected static TextBox Input(string hint, string value, Action<string> change, bool secret = false) =>
        new() { Class = "input", Watermark = hint, Text = value, IsPassword = secret, TextChanged = change };
    protected static ComboBox Select(string[] items, int index, Action<int> change) =>
        new() { ItemsSource = items, SelectedIndex = index, SelectedIndexChanged = i =>
            { if (i >= 0 && i < items.Length) change(i); } };

    protected static Div Region(Div node, string role = "client")
    {
        node.Attributes["data-window-region"] = role;
        return node;
    }

    protected string RootClass(string css, Window? window = null) =>
        OperatingSystem.IsLinux() && (window ?? HostWindow) is { WindowState: WindowState.Normal } w &&
        w.Capabilities.HasFlag(WindowCapabilities.TransparentBackground)
            ? css + " linuxRounded"
            : css;

    protected Node? CaptionButtons(bool closeOnly = false)
    {
        if (OperatingSystem.IsMacOS()) return null;
        var isLinux = OperatingSystem.IsLinux();
        AwAUI.UI.Button CaptionButton(AwAUI.Svg.SvgDocument glyph, string key, string role, Action click) => new()
        {
            AriaLabel = T(key), Class = "captionButton " + role,
            Attributes = { ["data-window-region"] = role },
            Children = [Icon(glyph, isLinux ? 10 : 11)],
            OnClick = _ => click()
        };
        var maximized = HostWindow?.WindowState == WindowState.Maximized;
        var minimize = CaptionButton(Icons.WinMinimize, "Minimize", "minimize", () => HostWindow?.Minimize());
        var maximize = CaptionButton(maximized ? Icons.WinRestore : Icons.WinMaximize, "Maximize", "maximize", () => HostWindow?.ToggleMaximize());
        var close = CaptionButton(Icons.WinClose, "Close", "close", () => HostWindow?.Close());
        if (closeOnly) return Box(isLinux ? "captionButtons linux" : "captionButtons", close);
        return DesktopWindowChrome.Left ? Box("captionButtons linux", close, minimize, maximize)
            : Box(isLinux ? "captionButtons linux" : "captionButtons", minimize, maximize, close);
    }

    protected Div TitleBar(string title, bool closeOnly = false)
    {
        var bar = Box(closeOnly ? "caption small" : "caption", Label(title, "captionTitle"),
            Box(DesktopWindowChrome.Left ? "captionLeft" : "captionRight", CaptionButtons(closeOnly)));
        return Region(bar, "caption");
    }

    protected static Node Tool(AwAUI.Svg.SvgDocument icon, string title, Action action, bool active = false, int iconSize = 18) =>
        new ToolTip
        {
            Content = title,
            Children = [new AwAUI.UI.Button
            {
                Class = active ? "tool active" : "tool", AriaLabel = title,
                Children = [Icon(icon, iconSize)], Attributes = { ["data-window-region"] = "client" },
                OnClick = e => { e.StopPropagation(); action(); }
            }]
        };

    protected static Node? Meter(double? value)
    {
        if (value == null) return null;
        var bar = Box("meterValue");
        bar.Style = FormattableString.Invariant($"width:{Math.Clamp(value.Value, 0, 1) * 100:0.##}%");
        return Box("meter", bar);
    }
    private static readonly Lazy<string> Css = new(() =>
    {
        using var reader = new StreamReader(typeof(Page).Assembly.GetManifestResourceStream("VoxlClient.Styles.Desktop.css")!);
        return reader.ReadToEnd();
    });
    protected override string GlobalStyleSheet => Css.Value;
}
