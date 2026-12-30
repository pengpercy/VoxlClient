using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using VoxlClient.Helpers;
using VoxlClient.Services;

namespace VoxlClient.Views;

public enum UpdateStage
{
    Checking,
    Available,
    UpToDate,
    Failed,
    Downloading,
    Extracting,
    ReadyToInstall,
    Installing
}

public partial class UpdateViewModel : ObservableObject
{
    private const string AppName = "VoxlClient";
    private readonly UpdateSettingsService? _settingsService;
    private readonly UiLocalization? _loc;
    private CancellationTokenSource? _cts;
    private string? _stagedUpdatePath;
    private string? _linuxUpdateDir;
    private string? _digest;

    public UpdateViewModel() : this(null, null)
    {
    }

    public UpdateViewModel(UpdateSettingsService? settingsService, UiLocalization? loc)
    {
        _settingsService = settingsService;
        Settings = settingsService?.Settings ?? new();
        _loc = loc;
        CurrentVersion = AppVersionProvider.GetCurrentVersion().TrimStart('v');
        AutoInstallUpdates = settingsService?.Settings.AutoInstallUpdates ?? false;
    }

    public event EventHandler? CloseRequested;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPromptMode), nameof(IsProgressMode), nameof(WindowTitle), nameof(StageText),
        nameof(IsIndeterminate), nameof(ShowCancel), nameof(CanCancel), nameof(ShowInstallAndRelaunch), nameof(ShowDismiss))]
    private UpdateStage _stage = UpdateStage.Checking;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NewVersion), nameof(UpdateTitleText), nameof(UpdateDescriptionText), nameof(ReleaseNotesText))]
    private ReleaseInfo _release = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIndeterminate))]
    private double _progress;

    [ObservableProperty]
    private string _detailText = string.Empty;

    [ObservableProperty]
    private bool _autoInstallUpdates;

    internal UpdateSettings Settings { get; }
    public bool CanAutoInstall => UpdateApplier.CanAutoInstall;
    public string InstallButtonText => CanAutoInstall
        ? Text("UpdateInstall", "Install Update")
        : Text("UpdateOpenRelease", "Open Download Page");

    public string CurrentVersion { get; }
    public string NewVersion => Release.TagName.TrimStart('v');
    public string ReleaseNotesText => string.IsNullOrWhiteSpace(Release.Body) ? Text("UpdateNoNotes", "No release notes provided.") : Release.Body.Trim();

    public bool IsPromptMode => Stage == UpdateStage.Available;
    public bool IsProgressMode => !IsPromptMode;
    public bool IsIndeterminate => Stage is UpdateStage.Checking or UpdateStage.Installing ||
        (Stage == UpdateStage.Downloading && Progress == 0);
    public bool ShowCancel => Stage is UpdateStage.Checking or UpdateStage.Downloading or UpdateStage.Extracting;
    public bool CanCancel => Stage is not (UpdateStage.Extracting or UpdateStage.Installing);
    public bool ShowInstallAndRelaunch => Stage == UpdateStage.ReadyToInstall;
    public bool ShowDismiss => Stage is UpdateStage.UpToDate or UpdateStage.Failed;

    public string WindowTitle => IsPromptMode
        ? Text("UpdateWindowTitlePrompt", "Software Update")
        : Format("UpdateWindowTitleProgress", "Updating {0}", AppName);

    public string UpdateTitleText => Format("UpdateTitleAvailable", "A new version of {0} is available!", AppName);

    public string UpdateDescriptionText => Format("UpdateDescription",
        "{0} {1} is now available—you have {2}. Would you like to download it now?", AppName, NewVersion, CurrentVersion);

    public string StageText => Stage switch
    {
        UpdateStage.Checking => Text("UpdateStageChecking", "Checking for updates…"),
        UpdateStage.Downloading => Text("UpdateStageDownloading", "Downloading update…"),
        UpdateStage.Extracting => Text("UpdateStageExtracting", "Extracting update…"),
        UpdateStage.Installing => Text("UpdateStageInstalling", "Installing update…"),
        UpdateStage.ReadyToInstall => Text("UpdateStageReady", "Ready to Install"),
        UpdateStage.UpToDate => Text("UpdateStageUpToDate", "You're up to date!"),
        UpdateStage.Failed => Text("UpdateStageFailed", "Update Failed"),
        _ => string.Empty
    };

    partial void OnAutoInstallUpdatesChanged(bool value)
    {
        if (_settingsService is null) return;
        _settingsService.Settings.AutoInstallUpdates = value;
    }

    public async Task CheckAsync()
    {
        var cts = ResetCancellation();
        Stage = UpdateStage.Checking;
        DetailText = string.Empty;
        try
        {
            var release = await new UpdateService().CheckForUpdatesAsync(CurrentVersion, cts.Token);
            if (release is null)
            {
                DetailText = Format("UpdateUpToDateDetail", "{0} {1} is currently the newest version available.", AppName, CurrentVersion);
                Stage = UpdateStage.UpToDate;
                return;
            }

            ShowAvailable(release);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            Fail(ex);
        }
    }

    public void ShowAvailable(ReleaseInfo release)
    {
        Release = release;
        Stage = UpdateStage.Available;
    }

    public async Task<bool> DownloadAndPrepareAsync(ReleaseInfo release)
    {
        Release = release;
        var cts = ResetCancellation();
        try
        {
            var asset = UpdateAssetSelector.SelectPreferredAsset(release)
                        ?? throw new InvalidOperationException(Text("UpdateStatusNoPackage", "No compatible update package found."));

            Stage = UpdateStage.Downloading;
            Progress = 0;
            DetailText = string.Empty;
            _digest = asset.Digest;
            var updateDir = OperatingSystem.IsLinux()
                ? (_linuxUpdateDir = Directory.CreateTempSubdirectory("VoxlClient-update-").FullName)
                : Path.Combine(Path.GetTempPath(), "VoxlClient", "updates", NewVersion);
            Directory.CreateDirectory(updateDir);
            var downloadPath = Path.Combine(updateDir, asset.Name);

            // Keep a single scale across download and preparation.
            const double downloadShare = 0.95;
            long lastRefresh = 0;
            var downloadProgress = new Progress<(long Received, long Total)>(p =>
            {
                if (Stage != UpdateStage.Downloading || cts.IsCancellationRequested) return;
                var now = Environment.TickCount64;
                if (p.Received > 0 && p.Received != p.Total && now - lastRefresh < 50) return;
                lastRefresh = now;
                Progress = p.Total > 0 ? downloadShare * p.Received / p.Total : 0;
                DetailText = p.Total > 0
                    ? $"{FormatSize(p.Received)} / {FormatSize(p.Total)}"
                    : FormatSize(p.Received);
            });
            var mirror = Settings.UpdateMirror;
            await Task.Run(() => new UpdateService().DownloadUpdateAsync(
                asset, downloadPath, downloadProgress, cts.Token, mirror), cts.Token);

            cts.Token.ThrowIfCancellationRequested();
            Stage = UpdateStage.Extracting;
            Progress = downloadShare;
            DetailText = string.Empty;
            var preparation = new Progress<double>(p =>
            {
                if (Stage == UpdateStage.Extracting && !cts.IsCancellationRequested)
                    Progress = downloadShare + (1 - downloadShare) * Math.Min(p, 0.99);
            });
            _stagedUpdatePath = await UpdateApplier.PrepareAsync(downloadPath, preparation, cts.Token);

            Progress = 1;
            Stage = UpdateStage.ReadyToInstall;
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        catch (Exception ex)
        {
            Fail(ex);
            return false;
        }
        finally
        {
            if (Stage != UpdateStage.ReadyToInstall) CleanLinuxDownload();
        }
    }

    [RelayCommand]
    private Task InstallUpdate()
    {
        if (!CanAutoInstall)
        {
            if (UpdateApplier.TryOpenReleasePage(Release.HtmlUrl))
                CloseRequested?.Invoke(this, EventArgs.Empty);
            else
            {
                DetailText = Text("UpdateStatusOpenReleaseFailed", "Could not open the release page.");
                Stage = UpdateStage.Failed;
            }
            return Task.CompletedTask;
        }
        return DownloadAndPrepareAsync(Release);
    }

    [RelayCommand]
    private void SkipThisVersion()
    {
        if (_settingsService is not null)
        {
            _settingsService.Settings.SkipVersion = Release.TagName;
            _settingsService.Save();
        }
        CloseRequested?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void RemindMeLater() => CloseRequested?.Invoke(this, EventArgs.Empty);

    [RelayCommand]
    private void Dismiss() => CloseRequested?.Invoke(this, EventArgs.Empty);

    [RelayCommand]
    private void CancelUpdate()
    {
        if (!CanCancel) return;
        Cancel();
        CloseRequested?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private async Task InstallAndRelaunch()
    {
        if (Stage != UpdateStage.ReadyToInstall || _stagedUpdatePath is null) return;
        if (LinuxUpdate.IsPackage)
        {
            Stage = UpdateStage.Installing;
            DetailText = Text("UpdateAuthorize", "Approve the system prompt to install the package.");
            try
            {
                if (!await LinuxUpdate.InstallAsync(_stagedUpdatePath, _digest))
                {
                    DetailText = Text("UpdatePackageFailed", "Package verification or installation failed, or authorization was cancelled.");
                    Stage = UpdateStage.Failed;
                    return;
                }
            }
            catch (Exception ex)
            {
                Fail(ex);
                return;
            }
            finally
            {
                CleanLinuxDownload();
            }
        }
        else if (!UpdateApplier.TryInstallAndRelaunch(_stagedUpdatePath))
        {
            DetailText = Text("UpdateStatusFailed", "Update failed.");
            Stage = UpdateStage.Failed;
            return;
        }

        // The detached AppImage updater now owns the download directory.
        _linuxUpdateDir = null;
        App.Desktop.Shutdown();
    }

    public void Cancel()
    {
        if (Stage == UpdateStage.Installing) return;
        _cts?.Cancel();
        if (Stage != UpdateStage.Downloading) CleanLinuxDownload();
    }

    private void CleanLinuxDownload()
    {
        if (_linuxUpdateDir is not { } dir) return;
        try { Directory.Delete(dir, true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        _linuxUpdateDir = null;
    }

    private CancellationTokenSource ResetCancellation()
    {
        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        return _cts;
    }

    private void Fail(Exception ex)
    {
        DetailText = ex is InvalidOperationException
            ? ex.Message
            : $"{Text("UpdateStatusFailed", "Update failed.")} {ex.Message}";
        Stage = UpdateStage.Failed;
    }

    private static string FormatSize(long bytes) => bytes switch
    {
        < 1024 * 1024 => $"{bytes / 1024.0:F0} KB",
        < 1024L * 1024 * 1024 => $"{bytes / 1024.0 / 1024.0:F1} MB",
        _ => $"{bytes / 1024.0 / 1024.0 / 1024.0:F2} GB"
    };

    private string Format(string key, string fallback, params object[] args) =>
        string.Format(CultureInfo.CurrentCulture, Text(key, fallback), args);

    private string Text(string key, string fallback)
    {
        if (_loc is not null)
            return _loc.Text(key, fallback);

        return fallback;
    }
}
