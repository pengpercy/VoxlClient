using VoxlClient.Helpers;
using VoxlClient.Services;
using System.ComponentModel;
using VoxlClient.ViewModels;

namespace VoxlClient.Views;

internal abstract partial class UpdateOptionsPage(UiLocalization loc, params INotifyPropertyChanged[] sources)
    : Page(loc, sources)
{
    private string? _draft;
    private bool _invalid;

    protected Node MirrorRow(UpdateSettings settings)
    {
        void Edit(string? value)
        {
            _draft = value;
            _invalid = false;
            Invalidate();
        }
        void Save()
        {
            if (UpdateService.NormalizeMirror(_draft) is not { } value)
            {
                _invalid = true;
                Invalidate();
                return;
            }
            settings.UpdateMirror = value;
            Edit(null);
        }
        var address = settings.UpdateMirror;
        if (_draft is null)
            return Box("row mirrorRow", Label(T("DownloadSource")),
                Label(string.IsNullOrEmpty(address) ? T("MirrorAuto") : address, "fill muted mirrorAddress"),
                Btn(T(string.IsNullOrEmpty(address) ? "UseMirror" : "EditMirror"), () => Edit(address)));
        return Box("col mirrorEditor", Label(T("DownloadSource")),
            Box("row", Box("fill", Input("https://mirror.example/", _draft, value => _draft = value)),
                Btn(T("Cancel"), () => Edit(null)), Btn(T("Save"), Save, true)),
            Label(T(_invalid ? "MirrorInvalid" : "MirrorHelp"), _invalid ? "mirrorError" : "muted"));
    }
}

internal sealed partial class SettingsPage(MainWindowViewModel vm) : UpdateOptionsPage(vm.Localization, vm.Settings)
{
    protected override Node Build()
    {
        var s = vm.Settings;
        if (HostWindow is { } window && window.Title != T("Settings")) window.Title = T("Settings");
        Div Choice(string label, string[] options, int index, Action<int> change) =>
            Box("row choice", Label(T(label), "fill"), Box("picker", Select(options, index, change)));
        Node Setting(string label, bool value, Action<bool> change) =>
            new AwAUI.Controls.CheckBox
            {
                Class = "setting", IsChecked = value, IsCheckedChanged = v => change(v == true),
                Children = [new Text(T(label))]
            };
        return Box(RootClass("root col settings"), TitleBar(T("Settings")),
            Box("fill scroll preferences",
                Label(T("Appearance"), "sectionTitle"),
                Box("groupBox", Choice("InterfaceLanguage", [T("System"), "简体中文", "English"], s.Language, x => s.Language = x),
                    Choice("Theme", [T("System"), T("Light"), T("Dark")], s.Theme, x => s.Theme = x)),
                Label(T("Sessions"), "sectionTitle"),
                Box("groupBox", Setting("StartFullscreen", s.StartFullscreen, x => s.StartFullscreen = x),
                    Setting("PinToolbar", s.PinToolbar, x => s.PinToolbar = x)),
                Label(T("NewDefaults"), "sectionTitle"),
                Box("groupBox", Setting("AutoResize", s.AutoResize, x => s.AutoResize = x),
                    Setting("AutoReconnect", s.Reconnect, x => s.Reconnect = x)),
                Label(T("Updates"), "sectionTitle"),
                Box("groupBox", Setting("StartupCheck", s.CheckOnStartup, x => s.CheckOnStartup = x),
                    vm.CanAutoInstall ? Setting("UpdateAutoInstall", s.AutoInstallUpdates, x => s.AutoInstallUpdates = x) : null,
                    vm.CanAutoInstall ? MirrorRow(s) : null,
                    Box("row choice", Label(vm.Version, "fill muted"),
                        Btn(T("CheckForUpdates"), () => vm.CheckForUpdatesCommand.Execute(null), true)))));
    }
}

internal sealed partial class UpdatePage(UpdateViewModel vm, UiLocalization loc) : UpdateOptionsPage(loc, vm, vm.Settings)
{
    protected override Node Build()
    {
        var prompt = vm.IsPromptMode;
        var buttons = Box("wrap",
            prompt ? Btn(T("UpdateSkipVersion"), () => vm.SkipThisVersionCommand.Execute(null)) : null,
            Box("fill"),
            prompt ? Btn(T("UpdateRemindLater"), () => vm.RemindMeLaterCommand.Execute(null)) : null,
            prompt ? Btn(vm.InstallButtonText, () => vm.InstallUpdateCommand.Execute(null), true) : null,
            vm.ShowCancel && vm.CanCancel ? Btn(T("Cancel"), () => vm.CancelUpdateCommand.Execute(null)) : null,
            vm.ShowInstallAndRelaunch ? Btn(T("UpdateInstallAndRelaunch"), () => vm.InstallAndRelaunchCommand.Execute(null), true) : null,
            vm.ShowDismiss ? Btn(T("UpdateOk"), () => vm.DismissCommand.Execute(null), true) : null);
        var logo = new Image
        {
            Source = ImageSource.FromBitmap(App.Desktop.MainWindow!.Icon!), Width = 56, Height = 56,
            Style = "flex-shrink:0", Alt = "VoxlClient"
        };
        var title = TitleBar(vm.WindowTitle, true);
        var root = RootClass("root col settings");
        if (!prompt && !vm.ShowDismiss)
        {
            var status = Box("fill col", Label(vm.StageText, "heading"),
                vm.IsIndeterminate ? Box("meter", Box("meterValue pulse")) : Meter(vm.Progress),
                Label(vm.DetailText, "muted"));
            return Box(root, title, Box("col updateProgress fill",
                Box("row progressStatus", logo, status), buttons));
        }

        return Box(root, title,
            Box(prompt ? "row update fill scroll" : "row update updateCompact fill", logo,
                Box(prompt ? "fill col releaseContent" : "fill col", Label(prompt ? vm.UpdateTitleText : vm.StageText, "heading"),
                    Label(prompt ? vm.UpdateDescriptionText : vm.DetailText, "muted"),
                    prompt ? Label(T("UpdateReleaseNotes"), "heading") : null,
                    prompt ? Box("scroll notes", Label(vm.ReleaseNotesText)) : null,
                    prompt && vm.CanAutoInstall ? Check(T("UpdateAutoInstall"), vm.AutoInstallUpdates, x => vm.AutoInstallUpdates = x) : null,
                    vm.CanAutoInstall ? MirrorRow(vm.Settings) : null,
                    buttons)));
    }
}
