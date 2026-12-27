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

    protected override string GlobalStyleSheet => """
        .root { position:relative; width:100%; height:100%; background:var(--aw-bg); color:var(--aw-text); font-size:14px; --aw-accent:#508252; }
        .row, .col, .wrap, .bar { display:flex; gap:10px; }
        .row, .bar { align-items:center; }
        .col { flex-direction:column; }
        .wrap { flex-wrap:wrap; align-content:flex-start; }
        .fill { flex:1; min-width:0; min-height:0; }
        .scroll { overflow-y:auto; }
        .pad { padding:22px; }
        .root.row { align-items:stretch; gap:0; }
        .icon { width:32px; height:32px; min-width:0; padding:0; border-radius:7px; }
        .side { width:184px; height:100%; padding:24px 12px; background:var(--aw-surface); border-right:1px solid var(--aw-border); }
        .title { font-size:22px; font-weight:650; }
        .heading { font-size:16px; font-weight:600; }
        .muted { opacity:0.68; font-size:12px; }
        .clip { overflow:hidden; white-space:nowrap; text-overflow:ellipsis; }
        .nav, .menuitem { padding:9px 12px; border-radius:6px; cursor:pointer; }
        .nav:hover, .menuitem:hover, .card:hover { background:rgba(128,155,175,0.13); }
        .selected { background:rgba(128,155,175,0.24); font-weight:600; }
        .primary { background:#508252; color:white; border:1px solid #508252; }
        .primary:hover { background:#426e45; }
        .panel, .card, .menu { border-radius:10px; background:var(--aw-surface); border:1px solid var(--aw-border); }
        .panel { padding:16px; }
        .card { width:228px; padding:12px; }
        .list { width:100%; }
        .preview { width:100%; height:116px; object-fit:contain; background:#182720; border-radius:6px; }
        .placeholder { display:flex; align-items:center; justify-content:center; color:#a7c5b0; font-size:26px; }
        .menu { position:absolute; width:190px; padding:2px; z-index:10; box-shadow:0 5px 22px #0003; }
        .error { color:#d44b46; }
        .input { width:100%; }
        .bar { padding:6px; background:rgba(24,30,31,0.92); color:white; gap:6px; border-radius:9px; }
        .bar .action, .bar .icon { background:transparent; color:white; border:none; border-radius:6px; }
        .bar .selected { background:#335a3c; color:#aaedac; }
        .bar .action:hover, .bar .icon:hover { background:#ffffff24; }
        .screen { position:absolute; top:0; left:0; width:100%; height:100%; background:black; object-fit:contain; object-position:50% 50%; }
        .floating { position:absolute; z-index:5; }
        """;
}
