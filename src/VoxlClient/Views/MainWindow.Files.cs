using System.Collections.ObjectModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using VoxlClient.Core.Protocol;
using VoxlClient.ViewModels;

namespace VoxlClient.Views;

public sealed record RemoteFileRow(string Name, string FullPath, bool IsDir, long Size, string DisplaySize);

public partial class MainWindow
{
    private readonly ObservableCollection<RemoteFileRow> _remoteFiles = [];
    private readonly DispatcherTimer _toastHideTimer = new() { Interval = TimeSpan.FromSeconds(3.2) };
    private string _currentRemotePath = "";
    private bool _fileTransferInitialized;

    private void InitializeFileTransfer(MainWindowViewModel vm)
    {
        if (_fileTransferInitialized)
            return;
        _fileTransferInitialized = true;

        RemoteFilesList.ItemsSource = _remoteFiles;
        _toastHideTimer.Tick += (_, _) =>
        {
            _toastHideTimer.Stop();
            TransferToast.IsVisible = false;
        };

        // Drag-and-drop onto the remote desktop session canvas
        SessionRoot.AddHandler(DragDrop.DragOverEvent, OnSessionDragOver);
        SessionRoot.AddHandler(DragDrop.DragLeaveEvent, OnSessionDragLeave);
        SessionRoot.AddHandler(DragDrop.DropEvent, OnSessionDrop);

        // Drag-and-drop directly into the open Files panel (uploads into current browsed folder)
        RemoteFilesPanel.AddHandler(DragDrop.DragOverEvent, OnFilesPanelDragOver);
        RemoteFilesPanel.AddHandler(DragDrop.DropEvent, OnFilesPanelDrop);

        // Intercept Cmd+V / Ctrl+V when local clipboard holds files (instead of text)
        RemoteSurface.LocalFilesPasteInterceptRequested += async () =>
        {
            if (Clipboard is null || vm.Session.Files is not { Upload: true })
                return false;

            try
            {
                var items = await Clipboard.TryGetValueAsync(DataFormat.File);
                if (items is null)
                    return false;

                var localPaths = ExtractLocalPaths([items]);
                if (localPaths.Count == 0)
                    return false;

                var targetDir = string.IsNullOrEmpty(vm.Session.Files.Dir) ? "" : vm.Session.Files.Dir;
                _ = UploadLocalPathsAsync(vm, localPaths, targetDir, dropPoint: null);
                return true;
            }
            catch
            {
                return false;
            }
        };
    }

    private void ResetFilesPanel()
    {
        RemoteFilesPanel.IsVisible = false;
        SessionDropOverlay.IsVisible = false;
        TransferToast.IsVisible = false;
        _toastHideTimer.Stop();
        _remoteFiles.Clear();
        _currentRemotePath = "";
    }

    private VoxlFilesClient? CreateFilesClient(MainWindowViewModel vm)
    {
        if (vm.Session.ActiveEndpoint is not { } ep)
            return null;
        return new VoxlFilesClient(ep, vm.Session.ActiveIgnoreTlsErrors);
    }

    private async void OnToggleFilesPanelClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm || !vm.IsConnected)
            return;

        if (RemoteFilesPanel.IsVisible)
        {
            RemoteFilesPanel.IsVisible = false;
            return;
        }

        RemoteFilesPanel.IsVisible = true;
        if (vm.Session.Files is not { } cfg || (!cfg.Upload && !cfg.Download))
        {
            _remoteFiles.Clear();
            RemoteFilesEmptyText.IsVisible = false;
            RemoteFilesStatusText.Text = vm.Localization.Text("FilesDisabled", "当前服务端未开启文件传输");
            return;
        }

        var initialDir = string.IsNullOrEmpty(_currentRemotePath) ? cfg.Dir : _currentRemotePath;
        await LoadRemoteDirectoryAsync(vm, initialDir);
    }

    private void OnCloseFilesPanelClick(object? sender, RoutedEventArgs e)
    {
        RemoteFilesPanel.IsVisible = false;
    }

    private async void OnFilesRefreshClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm && vm.IsConnected)
            await LoadRemoteDirectoryAsync(vm, _currentRemotePath);
    }

    private async void OnFilesUpClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm || !vm.IsConnected)
            return;
        var parent = GetParentRemotePath(_currentRemotePath);
        await LoadRemoteDirectoryAsync(vm, parent);
    }

    private async void OnFilesUploadClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm || !vm.IsConnected || vm.Session.Files is not { Upload: true })
            return;

        var selected = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = vm.Localization.Text("FilesUpload", "上传文件"),
            AllowMultiple = true
        });
        var paths = ExtractLocalPaths(selected);
        if (paths.Count > 0)
            await UploadLocalPathsAsync(vm, paths, _currentRemotePath, dropPoint: null);
    }

    private async void OnRemoteFileRowDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (sender is Control { DataContext: RemoteFileRow row } && row.IsDir &&
            DataContext is MainWindowViewModel vm && vm.IsConnected)
        {
            await LoadRemoteDirectoryAsync(vm, row.FullPath);
        }
    }

    private async void OnRemoteFileDownloadClick(object? sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is not Control { DataContext: RemoteFileRow row } ||
            DataContext is not MainWindowViewModel vm ||
            !vm.IsConnected ||
            vm.Session.Files is not { Download: true })
            return;

        var suggestedName = row.IsDir ? $"{row.Name}.zip" : row.Name;
        var destination = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = vm.Localization.Text("FilesDownload", "下载"),
            SuggestedFileName = suggestedName
        });
        var localPath = destination?.TryGetLocalPath();
        if (string.IsNullOrEmpty(localPath))
            return;

        using var client = CreateFilesClient(vm);
        if (client is null)
            return;

        ShowTransferToast(string.Format(vm.Localization.Text("FilesDownloading", "正在下载 {0}…"), suggestedName), 0, isIndeterminate: true);
        try
        {
            var progress = new Progress<(long Received, long Total)>(p =>
            {
                if (p.Total > 0)
                    ShowTransferToast(string.Format(vm.Localization.Text("FilesDownloading", "正在下载 {0}…"), suggestedName), (double)p.Received / p.Total, isIndeterminate: false);
            });
            await client.DownloadAsync(row.FullPath, localPath, progress);
            FinishTransferToast(string.Format(vm.Localization.Text("FilesDownloaded", "已下载 {0}"), suggestedName));
        }
        catch (Exception ex)
        {
            FinishTransferToast($"✗ {ex.Message}");
        }
    }

    private async Task LoadRemoteDirectoryAsync(MainWindowViewModel vm, string path)
    {
        using var client = CreateFilesClient(vm);
        if (client is null)
            return;

        RemoteFilesStatusText.Text = vm.Localization.Text("Refresh", "刷新") + "…";
        try
        {
            var listing = await client.ListAsync(path);
            _currentRemotePath = listing.Path;
            RemoteFilesPathText.Text = string.IsNullOrEmpty(_currentRemotePath) ? "~/" : $"~/{_currentRemotePath}";

            _remoteFiles.Clear();
            foreach (var entry in listing.Entries
                         .OrderByDescending(x => x.IsDir)
                         .ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase))
            {
                var full = string.IsNullOrEmpty(_currentRemotePath)
                    ? entry.Name
                    : $"{_currentRemotePath}/{entry.Name}";
                _remoteFiles.Add(new RemoteFileRow(entry.Name, full, entry.IsDir, entry.Size, entry.DisplaySize));
            }

            RemoteFilesEmptyText.IsVisible = _remoteFiles.Count == 0;
            RemoteFilesStatusText.Text = $"{_remoteFiles.Count}";
        }
        catch (Exception ex)
        {
            RemoteFilesStatusText.Text = ex.Message;
        }
    }

    private void OnSessionDragOver(object? sender, DragEventArgs e)
    {
        if (DataContext is not MainWindowViewModel { IsConnected: true } vm || vm.Session.Files is not { Upload: true })
            return;
        if (!e.DataTransfer.Contains(DataFormat.File))
            return;

        e.DragEffects = DragDropEffects.Copy;
        if (!RemoteFilesPanel.IsVisible)
            SessionDropOverlay.IsVisible = true;
        e.Handled = true;
    }

    private void OnSessionDragLeave(object? sender, DragEventArgs e)
    {
        SessionDropOverlay.IsVisible = false;
    }

    private async void OnSessionDrop(object? sender, DragEventArgs e)
    {
        SessionDropOverlay.IsVisible = false;
        if (DataContext is not MainWindowViewModel { IsConnected: true } vm || vm.Session.Files is not { Upload: true })
            return;

        var items = e.DataTransfer.TryGetFiles();
        if (items is null)
            return;

        var paths = ExtractLocalPaths(items);
        if (paths.Count == 0)
            return;

        e.Handled = true;
        (int X, int Y)? dropPoint = null;
        if (!RemoteFilesPanel.IsVisible &&
            !vm.Session.RemoteIsMac &&
            vm.Session.Files.Drop == true &&
            RemoteSurface.TryMapPointToDesktop(e.GetPosition(RemoteSurface), out var dx, out var dy))
        {
            dropPoint = (dx, dy);
        }

        var targetDir = RemoteFilesPanel.IsVisible ? _currentRemotePath : vm.Session.Files.Dir;
        await UploadLocalPathsAsync(vm, paths, targetDir, dropPoint);
    }

    private void OnFilesPanelDragOver(object? sender, DragEventArgs e)
    {
        if (DataContext is not MainWindowViewModel { IsConnected: true } vm || vm.Session.Files is not { Upload: true })
            return;
        if (!e.DataTransfer.Contains(DataFormat.File))
            return;

        e.DragEffects = DragDropEffects.Copy;
        e.Handled = true;
    }

    private async void OnFilesPanelDrop(object? sender, DragEventArgs e)
    {
        SessionDropOverlay.IsVisible = false;
        if (DataContext is not MainWindowViewModel { IsConnected: true } vm || vm.Session.Files is not { Upload: true })
            return;

        var items = e.DataTransfer.TryGetFiles();
        if (items is null)
            return;

        var paths = ExtractLocalPaths(items);
        if (paths.Count == 0)
            return;

        e.Handled = true;
        await UploadLocalPathsAsync(vm, paths, _currentRemotePath, dropPoint: null);
    }

    private async Task UploadLocalPathsAsync(
        MainWindowViewModel vm,
        IReadOnlyList<string> localPaths,
        string remoteDir,
        (int X, int Y)? dropPoint)
    {
        using var client = CreateFilesClient(vm);
        if (client is null)
            return;

        var filesToUpload = ExpandLocalFiles(localPaths);
        if (filesToUpload.Count == 0)
            return;

        string? batchId = null;
        List<string> receipts = [];
        if (dropPoint is { } pt)
            batchId = await client.TryDropStartAsync(pt.X, pt.Y);

        var uploaded = 0;
        var displayTarget = string.IsNullOrEmpty(remoteDir) ? "~/" : $"~/{remoteDir}";
        try
        {
            foreach (var (localFile, subPath) in filesToUpload)
            {
                var name = Path.GetFileName(localFile);
                var progress = new Progress<(long Sent, long Total)>(p =>
                {
                    var frac = p.Total > 0 ? (double)p.Sent / p.Total : 0;
                    ShowTransferToast(string.Format(vm.Localization.Text("FilesUploading", "正在上传 {0}…"), name), frac, isIndeterminate: p.Total <= 0);
                });
                ShowTransferToast(string.Format(vm.Localization.Text("FilesUploading", "正在上传 {0}…"), name), 0, isIndeterminate: false);
                var res = await client.UploadFileAsync(localFile, remoteDir, subPath, batchId, progress);
                if (!string.IsNullOrEmpty(res.DropReceipt))
                    receipts.Add(res.DropReceipt);
                uploaded++;
            }

            if (batchId is not null && receipts.Count > 0)
                await client.TryDropFinishAsync(batchId, receipts);

            var doneMsg = uploaded == 1
                ? string.Format(vm.Localization.Text("FilesUploaded", "已上传 {0} 到 {1}"), Path.GetFileName(filesToUpload[0].LocalFile), displayTarget)
                : string.Format(vm.Localization.Text("FilesUploadedCount", "已上传 {0} 个文件到 {1}"), uploaded, displayTarget);
            FinishTransferToast(doneMsg);

            if (RemoteFilesPanel.IsVisible)
                await LoadRemoteDirectoryAsync(vm, _currentRemotePath);
        }
        catch (Exception ex)
        {
            FinishTransferToast($"✗ {ex.Message}");
        }
    }

    private void ShowTransferToast(string message, double progress, bool isIndeterminate)
    {
        _toastHideTimer.Stop();
        TransferToastText.Text = message;
        TransferToastProgress.IsIndeterminate = isIndeterminate;
        TransferToastProgress.Value = Math.Clamp(progress, 0, 1);
        TransferToastProgress.IsVisible = true;
        TransferToast.IsVisible = true;
    }

    private void FinishTransferToast(string message)
    {
        TransferToastText.Text = message;
        TransferToastProgress.IsIndeterminate = false;
        TransferToastProgress.Value = 1;
        TransferToastProgress.IsVisible = false;
        TransferToast.IsVisible = true;
        _toastHideTimer.Stop();
        _toastHideTimer.Start();
    }

    private static List<string> ExtractLocalPaths(IEnumerable<IStorageItem> items)
    {
        var result = new List<string>();
        foreach (var item in items)
        {
            var p = item.TryGetLocalPath();
            if (!string.IsNullOrEmpty(p) && (File.Exists(p) || Directory.Exists(p)))
                result.Add(p);
        }
        return result;
    }

    private static List<(string LocalFile, string SubPath)> ExpandLocalFiles(IReadOnlyList<string> paths)
    {
        var list = new List<(string, string)>();
        foreach (var path in paths)
        {
            if (File.Exists(path))
            {
                list.Add((path, ""));
            }
            else if (Directory.Exists(path))
            {
                var rootName = Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                foreach (var file in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
                {
                    var relDir = Path.GetDirectoryName(Path.GetRelativePath(path, file))?.Replace('\\', '/') ?? "";
                    var sub = string.IsNullOrEmpty(relDir) || relDir == "." ? rootName : $"{rootName}/{relDir}";
                    list.Add((file, sub));
                }
            }
        }
        return list;
    }

    private static string GetParentRemotePath(string path)
    {
        var trimmed = path.Trim('/');
        if (string.IsNullOrEmpty(trimmed))
            return "";
        var idx = trimmed.LastIndexOf('/');
        return idx < 0 ? "" : trimmed[..idx];
    }
}
