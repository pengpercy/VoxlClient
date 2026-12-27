using System.Collections.Specialized;
using VoxlClient.ViewModels;

namespace VoxlClient.Views;

internal sealed partial class Dashboard(MainWindowViewModel vm, Window main) : Page(vm.Localization, vm)
{
    private HostItemViewModel? _menu;
    private Point _at;
    private Window? _settings;
    protected override void OnMount()
    {
        base.OnMount();
        vm.VisibleHosts.CollectionChanged += Refresh;
        main.Activated += Activated;
        vm.DeviceDialogVisibilityChanged += Editor;
    }
    protected override void OnUnmount()
    {
        vm.VisibleHosts.CollectionChanged -= Refresh;
        main.Activated -= Activated;
        vm.DeviceDialogVisibilityChanged -= Editor;
        base.OnUnmount();
    }
    private void Refresh(object? sender, NotifyCollectionChangedEventArgs e) => Invalidate();
    private void Activated(Window window) => ScheduleRefresh();

    private void ScheduleRefresh()
    {
        // A modal window can suppress the owner's frame request until it has closed.
        App.Post(() =>
        {
            if (!IsMounted) return;
            Invalidate();
            main.Host?.RequestFrame();
        });
    }

    private void Editor(bool open)
    {
        if (!open) return;
        var dialog = App.CreateWindow(vm.DeviceDialogTitle, 480, 530);
        dialog.Content = new DeviceEditor(vm);
        void Close(bool visible) { if (!visible && !dialog.IsClosed) dialog.Close(); }
        vm.DeviceDialogVisibilityChanged += Close;
        dialog.Closed += _ =>
        {
            vm.DeviceDialogVisibilityChanged -= Close;
            vm.CloseDeviceDialogCommand.Execute(null);
            vm.EditPassword = "";
            ScheduleRefresh();
        };
        _ = dialog.ShowDialogAsync(main);
    }

    private void Settings()
    {
        if (_settings is { IsClosed:false }) { App.Restore(_settings); return; }
        _settings = App.CreateWindow(T("Settings"), 510, 640);
        _settings.Content = new SettingsPage(vm);
        _settings.Show(main);
    }

    private Div Nav(AwAUI.Svg.SvgDocument icon, string key, string id) => new()
    {
        Class = vm.ActiveNav == id ? "nav row selected" : "nav row",
        OnClick = _ => vm.SelectNavCommand.Execute(id),
        Children = [Icon(icon), new Text(T(key))]
    };

    protected override Node Build()
    {
        var hosts = Box(vm.IsGridView ? "wrap" : "col");
        if (vm.IsGroupExpanded)
            foreach (var host in vm.VisibleHosts) hosts.Children!.Add(Card(host));
        var root = Box("root row",
            vm.IsSidebarVisible ? Box("side col", Label("VoxlClient", "title"),
                Nav(Icons.Star, "Favorites", "favorites"), Nav(Icons.Monitor, "Devices", "devices"), Nav(Icons.History, "Recent", "recent"),
                Box("fill"), Btn(T("Settings"), Settings), Label(vm.Version, "muted")) : null,
            Box("fill col pad", Box("row", IconButton(Icons.Sidebar, T("ToggleSidebar"), () => vm.ToggleSidebarCommand.Execute(null)),
                IconButton(Icons.Back, T("GoBack"), () => vm.GoBackCommand.Execute(null)), Label(vm.PageHeading, "title"), Box("fill"),
                !vm.IsSidebarVisible ? Btn(T("Settings"), Settings) : null,
                Btn("＋ " + T("AddDevice"), () => vm.OpenAddDeviceDialogCommand.Execute(null), true)),
                Box("row", Box("fill", Input(T("Search"), vm.SearchQuery, s => vm.SearchQuery = s)),
                    IconButton(vm.IsGridView ? Icons.List : Icons.Grid, vm.IsGridView ? T("ListView") : T("GridView"), () => vm.IsGridView = !vm.IsGridView),
                    IconButton(Icons.Sort, T("SortByName"), () => vm.ToggleSortOrderCommand.Execute(null)),
                    IconButton(Icons.Refresh, T("Refresh"), () => vm.RefreshDevicesCommand.Execute(null))),
                new Div { Class = "nav heading", OnClick = _ => vm.IsGroupExpanded = !vm.IsGroupExpanded,
                    Children = [new Text($"{vm.GroupChevron}  {vm.GroupHeading}  ·  {vm.VisibleHosts.Count}")] },
                Box("fill scroll", vm.HasVisibleHosts ? hosts :
                    Box("panel col", Label(T("EmptyTitle"), "heading"), Label(T("EmptyDesc"), "muted")))),
            _menu is { } h ? Menu(h) : null);
        root.OnKeyDownCapture = e =>
        {
            if (e.Key == "Escape") { _menu = null; Invalidate(); return; }
            if (!e.HasPrimaryModifier || e.IsRepeat) return;
            switch (e.PhysicalKey)
            {
                case PhysicalKey.KeyN: vm.OpenAddDeviceDialogCommand.Execute(null); break;
                case PhysicalKey.KeyR: vm.RefreshDevicesCommand.Execute(null); break;
                case PhysicalKey.Digit1: vm.IsGridView = true; break;
                case PhysicalKey.Digit2: vm.IsGridView = false; break;
                case PhysicalKey.KeyS when e.Modifiers.HasFlag(KeyModifiers.Alt):
                    vm.ToggleSidebarCommand.Execute(null);
                    break;
                default: return;
            }
            e.PreventDefault();
            e.StopPropagation();
        };
        root.OnPointerDown = _ => { if (_menu != null) { _menu = null; Invalidate(); } };
        return root;
    }

    private Div Card(HostItemViewModel host)
    {
        void Connect() => vm.ConnectHostCommand.Execute(host);
        void ShowMenu(Point p)
        {
            _menu = host;
            _at = new Point(Math.Max(0, Math.Min(p.X, main.ClientSize.Width - 200)),
                Math.Max(0, Math.Min(p.Y, main.ClientSize.Height - 235)));
            Invalidate();
        }
        var card = Box(vm.IsGridView ? "card col" : "card list row",
            vm.IsGridView ? host.Thumbnail is { } image
                ? new Image { Class = "preview", Source = ImageSource.FromBitmap(image), Alt = host.Name }
                : Box("preview placeholder", Icon(Icons.Monitor, 40)) : null,
            Box("fill col", Label((host.IsFavorite ? "★  " : "") + host.Name, "heading clip"),
                Label(host.Address, "muted clip"), host.LastConnectedAt != null ? Label(host.LastConnectedText, "muted clip") : null),
            Box("row", Btn(T("Connect"), Connect, true), Box("fill"),
                new Div { Class = "nav", OnClick = e => ShowMenu(e.Position), Children = [new Text("•••")] }));
        card.Key = host.Id;
        card.OnDoubleClick = _ => Connect();
        card.OnPointerDown = e =>
        {
            if (e.Button != PointerButtons.Right) return;
            e.StopPropagation();
            ShowMenu(e.Position);
        };
        return card;
    }

    private Div Menu(HostItemViewModel h)
    {
        Div Item(string text, Action action) => new() { Class = "menuitem", Children = [new Text(text)],
            OnClick = _ => { _menu = null; Invalidate(); action(); } };
        var menu = Box("menu", Item(T("Connect"), () => vm.ConnectHostCommand.Execute(h)),
            Item(h.FavoriteMenuLabel, () => vm.ToggleFavoriteCommand.Execute(h)),
            Item(T("Edit"), () => vm.OpenEditDeviceDialogCommand.Execute(h)),
            Item(T("Duplicate"), () => vm.DuplicateHostCommand.Execute(h)),
            Item(T("Delete"), async () =>
            {
                if (await Platform.Dialogs.ConfirmAsync($"{T("Delete")} “{h.Name}”?")) vm.DeleteHostCommand.Execute(h);
            }));
        menu.Style = FormattableString.Invariant($"left:{_at.X}px;top:{_at.Y}px");
        menu.OnPointerDown = e => e.StopPropagation();
        return menu;
    }
}

internal sealed partial class DeviceEditor(MainWindowViewModel vm) : Page(vm.Localization, vm)
{
    protected override Node Build()
    {
        var editor = Box("root col pad scroll",
            Label(vm.DeviceDialogTitle, "title"),
            Label(T("HostAddress")), Input(T("HostAddressPlaceholder"), vm.EditAddress, x => vm.EditAddress = x),
            Label(T("FriendlyName")), Input(T("Optional"), vm.EditName, x => vm.EditName = x),
            Box("row", Box("fill col", Label(T("Username")), Input(T("Optional"), vm.EditUsername, x => vm.EditUsername = x)),
                Box("fill col", Label(T("Password")), Input(T("Optional"), vm.EditPassword, x => vm.EditPassword = x, true))),
            Check(T("AutoResize"), vm.EditAutoResize, x => vm.EditAutoResize = x),
            Check(T("AutoReconnect"), vm.EditAutoReconnect, x => vm.EditAutoReconnect = x),
            Check(T("AllowSelfSigned"), vm.EditIgnoreTlsErrors, x => vm.EditIgnoreTlsErrors = x),
            Check(T("AddToFavorites"), vm.EditIsFavorite, x => vm.EditIsFavorite = x),
            Label(vm.DialogError ?? "", "error"),
            Box("row", Box("fill"), Btn(T("Cancel"), () => vm.CloseDeviceDialogCommand.Execute(null)),
                Btn(vm.DeviceDialogConfirmLabel, () => vm.SaveDeviceCommand.Execute(null), true)));
        editor.OnKeyDownCapture = e =>
        {
            if (e.Key == "Escape") vm.CloseDeviceDialogCommand.Execute(null);
        };
        return editor;
    }
}
