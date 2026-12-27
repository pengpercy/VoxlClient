using VoxlClient.Helpers;
using VoxlClient.ViewModels;

namespace VoxlClient.Views;

internal sealed partial class SettingsPage(MainWindowViewModel vm) : Page(vm.Localization, vm.Settings)
{
    protected override Node Build()
    {
        var s = vm.Settings;
        return Box("root col pad scroll", Label(T("Appearance"), "heading"),
            Box("panel col", Box("row", Label(T("InterfaceLanguage"), "fill"),
                Select([T("System"), "简体中文", "English"], s.Language, x => s.Language = x)),
                Box("row", Label(T("Theme"), "fill"), Select([T("System"), T("Light"), T("Dark")], s.Theme, x => s.Theme = x))),
            Label(T("Sessions"), "heading"),
            Box("panel col", Check(T("StartFullscreen"), s.StartFullscreen, x => s.StartFullscreen = x),
                Check(T("PinToolbar"), s.PinToolbar, x => s.PinToolbar = x),
                Label(T("NewDefaults"), "muted"), Check(T("AutoResize"), s.AutoResize, x => s.AutoResize = x),
                Check(T("AutoReconnect"), s.Reconnect, x => s.Reconnect = x)),
            Label(T("Updates"), "heading"),
            Box("panel col", Check(T("StartupCheck"), s.CheckOnStartup, x => s.CheckOnStartup = x),
                vm.CanAutoInstall ? Check(T("UpdateAutoInstall"), s.AutoInstallUpdates, x => s.AutoInstallUpdates = x) : null,
                Box("row", Label(vm.Version, "fill"), Btn(T("CheckForUpdates"), () => vm.CheckForUpdatesCommand.Execute(null)))),
            Label(vm.DecoderBackendLine, "muted"));
    }
}

internal sealed partial class UpdatePage(UpdateViewModel vm, UiLocalization loc) : Page(loc, vm)
{
    protected override Node Build() => Box("root col pad scroll",
        Label(vm.IsPromptMode ? vm.UpdateTitleText : vm.StageText, "heading"),
        Label(vm.IsPromptMode ? vm.UpdateDescriptionText : vm.DetailText),
        vm.IsPromptMode ? Box("fill scroll", Label(vm.ReleaseNotesText)) : Label(vm.Stage is UpdateStage.Downloading or UpdateStage.Extracting ? $"{vm.Progress:P0}" : ""),
        vm.IsPromptMode && vm.CanAutoInstall ? Check(T("UpdateAutoInstall"), vm.AutoInstallUpdates, x => vm.AutoInstallUpdates = x) : null,
        Box("wrap", vm.IsPromptMode ? Btn(T("UpdateSkipVersion"), () => vm.SkipThisVersionCommand.Execute(null)) : null,
            vm.IsPromptMode ? Btn(T("UpdateRemindLater"), () => vm.RemindMeLaterCommand.Execute(null)) : null,
            vm.IsPromptMode ? Btn(vm.InstallButtonText, () => vm.InstallUpdateCommand.Execute(null), true) : null,
            vm.ShowCancel && vm.CanCancel ? Btn(T("Cancel"), () => vm.CancelUpdateCommand.Execute(null)) : null,
            vm.ShowInstallAndRelaunch ? Btn(T("UpdateInstallAndRelaunch"), () => vm.InstallAndRelaunchCommand.Execute(null), true) : null,
            vm.ShowDismiss ? Btn(T("UpdateOk"), () => vm.DismissCommand.Execute(null)) : null));
}
