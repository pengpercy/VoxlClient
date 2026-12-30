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
        var logo = new Image
        {
            Source = ImageSource.FromBitmap(App.Desktop.MainWindow!.Icon!),
            Width = 64, Height = 64, Style = "flex-shrink:0", Alt = "VoxlClient"
        };
        var body = vm.IsPromptMode ? ReleasePrompt(logo) : vm.ShowDismiss ? Result(logo) : Progress(logo);
        return Box(RootClass("root col settings updateDialog"), TitleBar(vm.WindowTitle, true), body);
    }

    private Node ReleasePrompt(Node logo)
    {
        var actions = Box("row updateActions",
            Btn(T("UpdateSkipVersion"), () => vm.SkipThisVersionCommand.Execute(null)),
            Box("fill"),
            Btn(T("UpdateRemindLater"), () => vm.RemindMeLaterCommand.Execute(null)),
            Btn(vm.InstallButtonText, () => vm.InstallUpdateCommand.Execute(null), true));

        return Box("row update fill",
            Box("updatePromptLogo", logo),
            Box("fill col releaseContent",
                Label(vm.UpdateTitleText, "updateHeading"),
                Label(vm.UpdateDescriptionText, "updateDescription"),
                Label(T("UpdateReleaseNotes"), "heading"),
                ReleaseNotes(),
                vm.CanAutoInstall ? Check(T("UpdateAutoInstall"), vm.AutoInstallUpdates, x => vm.AutoInstallUpdates = x) : null,
                vm.CanAutoInstall ? MirrorRow(vm.Settings) : null,
                actions));
    }

    private Node ReleaseNotes()
    {
        // Render the headings and list items commonly used in GitHub release notes.
        var notes = Box("col scroll notes");
        foreach (var line in vm.ReleaseNotesText.Replace("\r\n", "\n").Split('\n'))
        {
            var content = line.Trim();
            if (content.Length == 0) continue;
            var heading = content.StartsWith('#') && content.TrimStart('#').StartsWith(' ');
            if (heading)
                content = content.TrimStart('#').TrimStart();
            else if (content.StartsWith("- ") || content.StartsWith("* "))
                content = "•  " + content[2..];

            content = System.Text.RegularExpressions.Regex.Replace(content, @"\*\*(.+?)\*\*|`([^`]+)`", "$1$2");
            notes.Children!.Add(Label(content, heading ? "notesHeading" : "notesParagraph"));
        }
        return notes;
    }

    private Node Progress(Node logo)
    {
        var cancel = Btn(T("Cancel"), () => vm.CancelUpdateCommand.Execute(null));
        cancel.IsEnabled = vm.CanCancel;
        Node? action = vm.ShowInstallAndRelaunch
            ? Btn(T("UpdateInstallAndRelaunch"), () => vm.InstallAndRelaunchCommand.Execute(null), true)
            : vm.ShowCancel ? cancel : null;

        return Box("row updateProgress fill",
            logo,
            Box("fill col progressStatus" + (vm.CanCancel ? "" : " preparing"),
                Label(vm.StageText, "updateHeading"),
                vm.IsIndeterminate ? Box("meter", Box("meterValue pulse")) : Meter(vm.Progress),
                Box("row progressFooter", Label(vm.DetailText, "fill progressDetail"), action)));
    }

    private Node Result(Node logo) =>
        Box("row updateResult fill",
            logo,
            Box("fill col",
                Label(vm.StageText, "updateHeading"),
                Label(vm.DetailText, "updateDescription"),
                vm.CanAutoInstall ? MirrorRow(vm.Settings) : null,
                Box("row updateActions", Box("fill"), Btn(T("UpdateOk"), () => vm.DismissCommand.Execute(null), true))));
}
