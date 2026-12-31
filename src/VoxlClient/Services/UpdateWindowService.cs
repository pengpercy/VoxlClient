using VoxlClient.Helpers;
using VoxlClient.Views;

namespace VoxlClient.Services;

/// <summary>
/// Single-window coordinator for the Sparkle-style update flow (mirrors Downio UpdateWindowService).
/// </summary>
public static class UpdateWindowService
{
    private static Window? _currentWindow;
    private static bool _isPreparingInBackground;

    public static bool ActivateExisting()
    {
        if (_currentWindow is not { } existing)
            return false;

        if (existing.WindowState == WindowState.Minimized)
            existing.WindowState = WindowState.Normal;

        existing.Activate();
        return true;
    }

    public static void CheckInteractively(UpdateSettingsService settingsService, UiLocalization loc, Window owner)
    {
        if (ActivateExisting()) return;

        var viewModel = new UpdateViewModel(settingsService, loc);
        Show(viewModel, owner, loc);
        _ = viewModel.CheckAsync();
    }

    public static async Task CheckAutomaticallyAsync(UpdateSettingsService settingsService, UiLocalization loc, Window owner)
    {
        if (_currentWindow is not null || _isPreparingInBackground) return;

        ReleaseInfo? release;
        try
        {
            release = await new UpdateService().CheckForUpdatesAsync(AppVersionProvider.GetCurrentVersion());
        }
        catch
        {
            return;
        }

        if (release is null || string.Equals(release.TagName, settingsService.Settings.SkipVersion, StringComparison.OrdinalIgnoreCase))
            return;

        var viewModel = new UpdateViewModel(settingsService, loc);
        if (!settingsService.Settings.AutoInstallUpdates || !viewModel.CanAutoInstall)
        {
            if (_currentWindow is not null) return;
            viewModel.ShowAvailable(release);
            Show(viewModel, owner, loc);
            return;
        }

        _isPreparingInBackground = true;
        try
        {
            if (!await viewModel.DownloadAndPrepareAsync(release) && !LinuxUpdate.IsPackage) return;
        }
        finally
        {
            _isPreparingInBackground = false;
        }

        if (_currentWindow is not null)
        {
            viewModel.Cancel();
            return;
        }
        Show(viewModel, owner, loc);
    }

    private static void Show(UpdateViewModel viewModel, Window owner, UiLocalization loc)
    {
        Size DialogSize() => viewModel.IsPromptMode ? new Size(660, 510)
            : viewModel.ShowDismiss && viewModel.CanAutoInstall ? new Size(560, 315) : new Size(460, 180);
        var size = DialogSize();
        var window = App.CreateWindow(viewModel.WindowTitle, size.Width, size.Height, 38);
        void CenterAfterResize(UIHost host)
        {
            var actual = window.ClientSize;
            if (Math.Abs(actual.Width - size.Width) > 1 || Math.Abs(actual.Height - size.Height) > 1)
                return;
            host.FrameCompleted -= CenterAfterResize;
            window.CenterOnOwner();
        }

        void ApplyConstraints()
        {
            // X11 reports the new size asynchronously. Setting Resizable=false immediately
            // after Resize would lock the window manager to the previous client size.
            var prompt = viewModel.IsPromptMode;
            var fixedLinuxSize = OperatingSystem.IsLinux() && !prompt;
            window.Resizable = prompt || fixedLinuxSize;
            window.MinWidth = prompt ? 600 : fixedLinuxSize ? size.Width : null;
            window.MinHeight = prompt ? 480 : fixedLinuxSize ? size.Height : null;
            if (fixedLinuxSize)
            {
                window.MaxWidth = size.Width;
                window.MaxHeight = size.Height;
            }
        }

        viewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(viewModel.Stage) || window.IsClosed) return;
            window.Title = viewModel.WindowTitle;
            var nextSize = DialogSize();
            if (nextSize.Equals(size)) return;
            size = nextSize;
            // Allow the compact checking dialog to grow before enforcing size constraints.
            window.Resizable = true;
            window.MaxWidth = null;
            window.MaxHeight = null;
            window.MinWidth = null;
            window.MinHeight = null;
            window.Resize(size);
            ApplyConstraints();
            if (OperatingSystem.IsLinux() && window.Host is { } host)
            {
                host.FrameCompleted -= CenterAfterResize;
                host.FrameCompleted += CenterAfterResize;
                host.RequestFrame();
                return;
            }
            App.Post(() =>
            {
                if (!window.IsClosed && window.IsVisible) window.CenterOnOwner();
            });
        };
        ApplyConstraints();
        window.Content = new UpdatePage(viewModel, loc);
        viewModel.CloseRequested += (_, _) => window.Close();
        window.ClosingRequested += e => { if (!viewModel.CanCancel) e.Cancel = true; };
        window.Closed += _ => viewModel.Cancel();
        _currentWindow = window;
        window.Closed += _ =>
        {
            if (ReferenceEquals(_currentWindow, window))
                _currentWindow = null;
        };

        if (owner.IsVisible)
        {
            window.Show(owner);
        }
        else
        {
            window.StartupLocation = WindowStartupLocation.CenterScreen;
            window.Show();
        }
    }
}
