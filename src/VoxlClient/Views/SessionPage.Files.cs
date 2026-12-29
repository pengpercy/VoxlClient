using VoxlClient.Core.Protocol;

namespace VoxlClient.Views;

internal sealed partial class SessionPage
{
    private bool _filesOpen, _dropping;
    private double? _progress;
    private string _directory = "";
    private List<VoxlFileEntry> _entries = [];
    private string? _transfer;
    private int _notification, _listing;

    private async void Notify(string message, double? progress = null)
    {
        var id = ++_notification;
        _transfer = message;
        _progress = progress;
        if (IsMounted) Invalidate();
        await Task.Delay(3200);
        if (!IsMounted || id != _notification) return;
        _transfer = null;
        Invalidate();
    }

    private VoxlFilesClient Client()
    {
        if (Session is not VoxlSessionClient voxl || voxl.ActiveEndpoint is not { } endpoint)
            throw new InvalidOperationException(T("FilesDisabled"));
        return new(endpoint, voxl.ActiveIgnoreTlsErrors);
    }

    private void ToggleFiles()
    {
        if (!_filesOpen && Session.Files == null) { Notify(T("FilesDisabled")); return; }
        _filesOpen = !_filesOpen;
        UpdateSystemCursor();
        if (_filesOpen) _ = ListFiles(_directory);
        else HideLater();
        Invalidate();
    }

    private async Task ListFiles(string path)
    {
        var id = ++_listing;
        try
        {
            using var client = Client();
            var result = await client.ListAsync(path, _closed.Token);
            if (!IsMounted || id != _listing) return;
            _directory = result.Path;
            _entries = result.Entries.OrderByDescending(x => x.IsDir).ThenBy(x => x.Name).ToList();
            Invalidate();
        }
        catch (Exception ex) { Notify(ex.Message); }
    }

    private Div FilesPanel()
    {
        Node IconBtn(AwAUI.Svg.SvgDocument glyph, string tip, Action action, string? label = null) =>
            new AwAUI.Controls.ToolTip
            {
                Content = tip,
                Children = [new AwAUI.UI.Button
                {
                    Class = label == null ? "fileIconBtn" : "fileIconBtn fileUploadBtn",
                    AriaLabel = tip,
                    Children = label == null ? [Icon(glyph, 14)] : [Icon(glyph, 14), new Text(label)],
                    OnClick = e => { e.StopPropagation(); action(); }
                }]
            };

        var header = Box("filesHeader row",
            Box("row filesTitle fill", Icon(Icons.Folder, 16), Label(T("FilesPanelTitle"), "filesTitleText clip")),
            Box("row filesActions",
                IconBtn(Icons.Back, T("FilesUp"), () => _ = ListFiles(GetParentRemotePath(_directory))),
                IconBtn(Icons.Refresh, T("Refresh"), () => _ = ListFiles(_directory)),
                Session.Files?.Upload == true ? IconBtn(Icons.Upload, T("FilesUpload"), PickFiles, T("FilesUpload")) : null,
                IconBtn(Icons.Close, T("Close"), ToggleFiles)));

        var pathBar = Box("filesPath", Label("~/" + _directory, "clip"));

        var list = Box("filesList col scroll");
        foreach (var entry in _entries)
        {
            var path = string.IsNullOrEmpty(_directory) ? entry.Name : _directory + "/" + entry.Name;
            var glyph = entry.IsDir ? Icon(Icons.FilledFolder, 16) : Icon(Icons.File, 15);
            var iconWrap = Box(entry.IsDir ? "fileGlyph dir" : "fileGlyph", glyph);
            var row = Box("fileRow row",
                iconWrap,
                Label(entry.Name, "fileName fill clip"),
                Label(entry.DisplaySize, "fileSize"),
                Session.Files?.Download == true
                    ? IconBtn(Icons.Download, T("FilesDownload"), () => _ = Download(entry, path))
                    : null);
            row.OnDoubleClick = e => { _ = entry.IsDir ? ListFiles(path) : Download(entry, path); };
            list.Children!.Add(row);
        }

        var body = _entries.Count == 0
            ? Box("filesBody filesEmpty", Label(T("FilesEmpty"), "muted"))
            : Box("filesBody", list);

        var statusText = _transfer ?? T("FilesDropHint");
        var footer = Box("filesFooter", Label(statusText, "clip"));

        var panel = Box("floating filesDrawer col", header, pathBar, body, footer);
        panel.OnPointerDown = e => e.StopPropagation();
        return panel;
    }

    private async void PickFiles()
    {
        try
        {
            var files = await Platform.Files.OpenFilesAsync(new FilePickerOptions { AllowMultiple = true });
            await Upload(files, _directory, null);
        }
        catch (Exception ex) { Notify(ex.Message); }
    }

    private void DragOver(DragEvent e)
    {
        if (Session.Files?.Upload != true || e.Data.Files.Count == 0) return;
        if (!_dropping) { _dropping = true; Invalidate(); }
        e.Effect = DragDropEffects.Copy;
        e.PreventDefault();
    }

    private void Drop(DragEvent e)
    {
        _dropping = false;
        Invalidate();
        if (Session.Files is not { Upload:true } files || e.Data.Files.Count == 0) return;
        e.PreventDefault();
        _ = Upload(e.Data.Files, _filesOpen ? _directory : files.Dir, _filesOpen ? null : Map(e.Position));
    }

    private async Task Upload(IReadOnlyList<StorageFile> items, string dir, (int X,int Y)? drop)
    {
        try
        {
            using var client = Client();
            var ct = _closed.Token;
            var paths = items.Select(x => x.Path).ToArray();
            var files = await Task.Run(() => ExpandLocalFiles(paths), ct);
            if (files.Count == 0) return;
            var batch = drop is { } p ? await client.TryDropStartAsync(p.X,p.Y,ct) : null;
            List<string> receipts = [];
            foreach (var (file, sub) in files)
            {
                var name = Path.GetFileName(file);
                var message = string.Format(T("FilesUploading"), name);
                Notify(message);
                var result = await client.UploadFileAsync(file, dir, sub, batch, Progress(message), ct);
                if (result.DropReceipt is { Length:>0 } receipt) receipts.Add(receipt);
            }
            if (batch != null && receipts.Count > 0) await client.TryDropFinishAsync(batch, receipts, ct);
            Notify(string.Format(T("FilesUploadedCount"), files.Count, "~/" + dir));
            if (_filesOpen) await ListFiles(_directory);
        }
        catch (Exception ex) { Notify(ex.Message); }
    }

    private IProgress<(long,long)> Progress(string message)
    {
        int last = -1;
        return new Progress<(long,long)>(p =>
        {
            if (p.Item2 <= 0 || !IsMounted) return;
            int percent = (int)(100d * p.Item1 / p.Item2);
            if (percent == last) return;
            last = percent;
            Notify($"{message} {percent}%", percent / 100d);
        });
    }

    private async Task Download(VoxlFileEntry entry, string path)
    {
        if (Session.Files?.Download != true) return;
        try
        {
            var name = Path.GetFileName(entry.Name) + (entry.IsDir ? ".zip" : "");
            var target = await Platform.Files.SaveFileAsync(new FilePickerOptions { SuggestedFileName = name });
            if (target == null) return;
            using var client = Client();
            var message = string.Format(T("FilesDownloading"), name);
            Notify(message);
            await client.DownloadAsync(path, target.Path, Progress(message), _closed.Token);
            Notify(string.Format(T("FilesDownloaded"), name));
        }
        catch (Exception ex) { Notify(ex.Message); }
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
