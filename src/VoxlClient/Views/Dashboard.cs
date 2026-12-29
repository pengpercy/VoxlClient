using System.Collections.Specialized;
using AwAUI.Controls.Primitives;
using AwAUI.Svg;
using VoxlClient.Helpers;
using VoxlClient.ViewModels;

namespace VoxlClient.Views;

internal sealed partial class Dashboard(MainWindowViewModel vm, Window main) : Page(vm.Localization, vm)
{
    private static readonly bool Left = DesktopWindowChrome.Left;
    private HostItemViewModel? _menu;
    private Point _at;
    private Window? _settings;
    private float _width = 212;
    private bool _resizing, _closingSheet, _switching;
    private int _sheetGeneration, _viewGeneration;
    private readonly Ref<Element> _search = new();

    protected override void OnMount()
    {
        base.OnMount();
        vm.VisibleHosts.CollectionChanged += Refresh;
        main.Activated += Activated;
        main.Deactivated += Dismiss;
        main.StateChanged += StateChanged;
        vm.SettingsRequested += Settings;
        vm.DeviceDialogVisibilityChanged += Editor;
        vm.ViewModeChanged += SwitchView;
    }

    protected override void OnUnmount()
    {
        vm.VisibleHosts.CollectionChanged -= Refresh;
        main.Activated -= Activated;
        main.Deactivated -= Dismiss;
        main.StateChanged -= StateChanged;
        vm.SettingsRequested -= Settings;
        vm.DeviceDialogVisibilityChanged -= Editor;
        vm.ViewModeChanged -= SwitchView;
        base.OnUnmount();
    }

    private void Refresh(object? sender, NotifyCollectionChangedEventArgs e) => Invalidate();
    private void Activated(Window window) => App.Post(() => { Invalidate(); main.Host?.RequestFrame(); });
    private void StateChanged(Window window) => Invalidate();
    private void Dismiss(Window window)
    {
        _menu = null;
        _resizing = false;
        Invalidate();
    }

    private async void Editor(bool open)
    {
        _menu = null;
        var id = ++_sheetGeneration;
        _closingSheet = !open;
        Invalidate();
        if (open) return;
        await Task.Delay(200);
        if (id != _sheetGeneration || !IsMounted) return;
        _closingSheet = false;
        vm.EditPassword = "";
        Invalidate();
    }

    private async void SwitchView(bool grid)
    {
        var id = ++_viewGeneration;
        _switching = true;
        Invalidate();
        await Task.Delay(220);
        if (id == _viewGeneration) { _switching = false; Invalidate(); }
    }

    private void Settings()
    {
        if (_settings is { IsClosed: false }) { App.Restore(_settings); return; }
        if (!main.IsVisible) App.Restore(main);
        _settings = App.CreateWindow(T("Settings"), 530, 664, 44);
        _settings.MinWidth = 470;
        _settings.MinHeight = 360;
        _settings.Content = new SettingsPage(vm);
        _settings.Show(main);
    }

    private Div Search()
    {
        var input = Input(T("Search"), vm.SearchQuery, x => vm.SearchQuery = x);
        input.Ref = _search;
        return Region(Box("search row", Icon(Icons.Search, 15), Box("fill", input)));
    }

    private Div Navigation()
    {
        var compact = !Left && !vm.IsSidebarVisible;
        Node Nav(SvgDocument icon, string key, Action action, bool accent = true, bool active = false) => new AwAUI.UI.Button
        {
            Class = (accent ? "nav row accentNav" : "nav row settingsNav") + (active ? " active" : ""),
            AriaLabel = T(key), OnClick = _ => action(),
            Children = [Icon(icon, accent ? 17 : 22), compact ? null : new Text(T(key))]
        };
        var pill = Box("pill");
        pill.Style = $"transform:translateY({(vm.IsFavoritesNav ? 0 : vm.IsDevicesNav ? 35 : 70)}px)";
        var nav = Box("navStack col", pill,
            Nav(Icons.Star, "Favorites", () => vm.SelectNavCommand.Execute("favorites"), active: vm.IsFavoritesNav),
            Nav(Icons.Monitor, "Devices", () => vm.SelectNavCommand.Execute("devices"), active: vm.IsDevicesNav),
            Nav(Icons.History, "Recent", () => vm.SelectNavCommand.Execute("recent"), active: vm.IsRecentNav));
        var side = Box("side col",
            Left ? Region(Box("sideCaption"), "caption") : null,
            Left ? Search() : null, nav, Box("fill"), Nav(Icons.Settings, "Settings", Settings, accent: false));
        if (Left) side.Style = FormattableString.Invariant($"width:{_width}px");
        var host = Box("sideHost" + (_resizing ? " sizing" : "") + (Left ? "" : " rail"), side);
        if (vm.IsSidebarVisible || Left)
            host.Style = FormattableString.Invariant($"width:{(vm.IsSidebarVisible ? _width : 0)}px");
        return host;
    }

    private Div Splitter()
    {
        var splitter = Box("splitter");
        splitter.Style = FormattableString.Invariant($"left:{_width - 3}px");
        splitter.OnPointerDown = e =>
        {
            if (e.Button != PointerButtons.Left) return;
            _resizing = true;
            e.CurrentTarget?.SetPointerCapture(e.PointerId);
            Invalidate();
        };
        splitter.OnPointerMove = e =>
        {
            if (!_resizing) return;
            _width = Math.Clamp(e.Position.X, 160, 400);
            Invalidate();
        };
        splitter.OnPointerUp = splitter.OnPointerCancel = e =>
        {
            _resizing = false;
            e.CurrentTarget?.ReleasePointerCapture(e.PointerId);
            Invalidate();
        };
        return splitter;
    }

    private Node Toggle() => Left
        ? Tool(Icons.Sidebar, T("ToggleSidebar"), () => vm.ToggleSidebarCommand.Execute(null), iconSize: 21)
        : Tool(Icons.Menu, T("ToggleSidebar"), () => vm.ToggleSidebarCommand.Execute(null), iconSize: 13);

    private Div TopBar() => Region(Box("row topBar",
        Region(Box("row", Toggle(), Tool(Icons.ArrowBack, T("GoBack"), () => vm.GoBackCommand.Execute(null), iconSize: 13),
            new Image { Source = ImageSource.FromBitmap(main.Icon!), Width = 18, Height = 18, Style = "flex-shrink:0", Alt = "VoxlClient" },
            Label("VoxlClient", "heading"))),
        Box("fill"), Box("centerSearch", Search()), Box("fill"), CaptionButtons()), "caption");

    private Div Workspace()
    {
        var toolbar = Box("row toolbar", Label(vm.PageHeading, "heading fill"),
            Region(Box("row tools",
                Tool(Icons.Grid, T("GridView"), () => vm.IsGridView = true, vm.IsGridView),
                Tool(Icons.List, T("ListView"), () => vm.IsGridView = false, vm.IsListView),
                Tool(Icons.Sort, T("SortByName"), () => vm.ToggleSortOrderCommand.Execute(null)),
                Tool(Icons.Add, T("AddDevice"), () => vm.OpenAddDeviceDialogCommand.Execute(null)),
                Tool(Icons.Refresh, T("Refresh"), () => vm.RefreshDevicesCommand.Execute(null)))));
        if (Left)
        {
            Region(toolbar, "caption");
            if (!vm.IsSidebarVisible) toolbar.Style = "padding-left:144px";
        }
        var header = Box(vm.IsGroupExpanded ? "group row" : "group row folded",
            Box("chevron", Icon(Icons.Down, 14)), Label(vm.GroupHeading));
        header.OnClick = _ => vm.IsGroupExpanded = !vm.IsGroupExpanded;
        Div Hosts(bool grid)
        {
            bool outgoing = grid != vm.IsGridView;
            var list = Box((grid ? "tiles wrap" : "rows col") + (outgoing ? " leaving" : " entering"));
            list.Key = grid ? "grid" : "list";
            foreach (var host in vm.VisibleHosts) list.Children!.Add(Card(host, grid));
            return list;
        }
        var section = Box(vm.IsGroupExpanded ? "section" : "section collapsed",
            vm.IsGridView || _switching ? Hosts(true) : null, vm.IsListView || _switching ? Hosts(false) : null);
        return Box("workspace fill col", toolbar, vm.HasVisibleHosts ? Box("fill scroll canvas", header, section) :
            Box("empty col fill", Label(T("EmptyTitle"), "heading"), Label(T("EmptyDesc"), "muted"),
                Btn(T("AddDevice"), () => vm.OpenAddDeviceDialogCommand.Execute(null), true)));
    }

    protected override Node Build()
    {
        var leftButtons = Box("stationary row", CaptionButtons(), Toggle());
        if (OperatingSystem.IsMacOS()) leftButtons.Style = "left:82px";
        var body = Box("body fill", Navigation(), Workspace(), vm.IsSidebarVisible ? Splitter() : null,
            Left ? Region(leftButtons) : null);
        var rootCss = OperatingSystem.IsMacOS() ? "root dashboard mac col"
            : Left ? "root dashboard col" : "root dashboard rightLayout col";
        var root = Box(RootClass(rootCss, main),
            Left ? null : Box("headerWash", Box("headerFade")),
            Left ? null : TopBar(), body, _menu is { } h ? Menu(h) : null,
            vm.IsDeviceDialogOpen || _closingSheet ? Sheet() : null);
        root.OnKeyDownCapture = Shortcut;
        root.OnPointerDownCapture = e =>
        {
            for (var element = e.Target; element != null; element = element.Parent)
                if (element == _search.Current) return;
            if (Root?.FocusManager.FocusedElement == _search.Current) _search.Current?.Blur();
        };
        return root;
    }

    private void Shortcut(KeyEvent e)
    {
        if (vm.IsDeviceDialogOpen)
        {
            if (e.Key == "Escape") vm.CloseDeviceDialogCommand.Execute(null);
            else return;
        }
        else if (e.Key == "Escape") Dismiss(main);
        else
        {
            if (!e.HasPrimaryModifier || e.IsRepeat) return;
            switch (e.PhysicalKey)
            {
                case PhysicalKey.KeyN: vm.OpenAddDeviceDialogCommand.Execute(null); break;
                case PhysicalKey.KeyR: vm.RefreshDevicesCommand.Execute(null); break;
                case PhysicalKey.Digit1: vm.IsGridView = true; break;
                case PhysicalKey.Digit2: vm.IsGridView = false; break;
                case PhysicalKey.Comma: Settings(); break;
                case PhysicalKey.KeyS when e.Modifiers.HasFlag(KeyModifiers.Alt): vm.ToggleSidebarCommand.Execute(null); break;
                default: return;
            }
        }
        e.PreventDefault();
        e.StopPropagation();
    }

    private Div Card(HostItemViewModel host, bool grid)
    {
        var image = host.Thumbnail is { } source
            ? new Image { Class = "preview", Source = source, Alt = host.Name } : null;
        var active = ReferenceEquals(_menu, host) ? " menuOpen" : "";
        var card = grid ? Box("tile" + active,
            image ?? (Node)Label(host.Address, "placeholder clip"), Box("shade"), Label(host.Name, "alias clip"),
            host.ShowProtocolBadge ? Label(host.ProtocolBadge, "protoBadge") : null,
            host.IsFavorite ? Box("badge", Icon(Icons.FilledStar, 15)) : null,
            Box("actions row", Tool(Icons.Edit, T("Edit"), () => vm.OpenEditDeviceDialogCommand.Execute(host)),
                Tool(Icons.Trash, T("Delete"), () => Delete(host)),
                Tool(host.IsFavorite ? Icons.FilledStar : Icons.Star, host.FavoriteMenuLabel, () => vm.ToggleFavoriteCommand.Execute(host))),
            Box("ring"))
            : Box("listItem row" + active, Box("miniature", image),
                Box("fill col details",
                    Box("row titleRow", Label(host.Name, "clip heading"),
                        host.ShowProtocolBadge ? Label(host.ProtocolBadge, "protoBadge inline") : null),
                    Label(host.Address, "clip muted")),
                Label(host.LastConnectedText, "muted"));
        card.Key = host.Id;
        card.TabIndex = 0;
        card.OnDoubleClick = e =>
        {
            if (e.Button != PointerButtons.Right) vm.ConnectHostCommand.Execute(host);
        };
        card.OnKeyDown = e => { if (e.Key == "Enter" && e.Target == e.CurrentTarget) vm.ConnectHostCommand.Execute(host); };
        card.OnPointerDown = e =>
        {
            if (e.Button != PointerButtons.Right) return;
            _menu = host;
            _at = new Point(Math.Clamp(e.Position.X, 0, Math.Max(0, main.ClientSize.Width - 150)),
                Math.Clamp(e.Position.Y, 0, Math.Max(0, main.ClientSize.Height - 155)));
            Invalidate();
        };
        return card;
    }

    private async void Delete(HostItemViewModel host)
    {
        if (await Platform.Dialogs.ConfirmAsync($"{T("Delete")} “{host.Name}”?")) vm.DeleteHostCommand.Execute(host);
    }

    private Div Menu(HostItemViewModel h)
    {
        Node Item(string text, Action action) => new AwAUI.UI.Button(text)
        {
            Class = "menuitem", OnClick = _ => { Dismiss(main); action(); }
        };
        var connected = App.IsSessionOpen(h.Id);
        var menu = Box("menu col",
            Item(T(connected ? "Disconnect" : "Connect"), () =>
            {
                if (connected) App.CloseSession(h.Id);
                else vm.ConnectHostCommand.Execute(h);
            }),
            Box("separator"),
            Item(T("Edit"), () => vm.OpenEditDeviceDialogCommand.Execute(h)),
            Item(T("Duplicate"), () => vm.DuplicateHostCommand.Execute(h)),
            Item(T("Delete"), () => Delete(h)), Box("separator"),
            Item(h.FavoriteMenuLabel, () => vm.ToggleFavoriteCommand.Execute(h)));
        menu.Style = FormattableString.Invariant($"left:{_at.X}px;top:{_at.Y}px");
        var overlay = Box("overlay", menu);
        overlay.OnPointerDown = e => { if (e.Target == e.CurrentTarget) Dismiss(main); };
        return overlay;
    }

    private Node Sheet()
    {
        Div Field(string key, string value, Action<string> change, bool secret = false, string? placeholder = null) =>
            Box("row", Label(T(key), "fieldLabel"),
                Box("fill", Input(placeholder ?? T("Optional"), value, change, secret)));
        Node Tab(string key, int index) => new AwAUI.UI.Button(T(key))
        {
            Class = vm.DialogTabIndex == index ? "tab active" : "tab", OnClick = _ => vm.DialogTabIndex = index
        };
        var protoIndex = (int)vm.EditProtocol;
        var protoField = Box("row", Label(T("Protocol"), "fieldLabel"),
            Box("fill", Select(["Voxl (H.264)", "VNC (RFB)", "RDP (FreeRDP)"], protoIndex, i =>
            {
                vm.EditProtocol = (VoxlClient.Core.Storage.DesktopProtocol)i;
            })));
        var connTitle = vm.EditProtocol switch
        {
            VoxlClient.Core.Storage.DesktopProtocol.Vnc => T("ProtocolVncTitle"),
            VoxlClient.Core.Storage.DesktopProtocol.Rdp => T("ProtocolRdpTitle"),
            _ => T("ProtocolAutoDetect")
        };
        var connDesc = vm.EditProtocol switch
        {
            VoxlClient.Core.Storage.DesktopProtocol.Vnc => T("ProtocolVncDesc"),
            VoxlClient.Core.Storage.DesktopProtocol.Rdp => T("ProtocolRdpDesc"),
            _ => T("ProtocolAutoDetectDesc")
        };
        var content = vm.DialogTabIndex switch
        {
            1 => Box("col", Check(T("AutoResize"), vm.EditAutoResize, x => vm.EditAutoResize = x), Label(T("DisplayTip"), "muted")),
            2 => Box("col", Label(connTitle, "heading"), Label(connDesc),
                Label(vm.DecoderBackendLine, "backend")),
            _ => Box("col general", Field("FriendlyName", vm.EditName, x => vm.EditName = x),
                Field("Username", vm.EditUsername, x => vm.EditUsername = x),
                vm.EditProtocol == VoxlClient.Core.Storage.DesktopProtocol.Rdp
                    ? Field("Domain", vm.EditDomain, x => vm.EditDomain = x) : null,
                Box("separator"),
                Box("col options", Check(T("AutoReconnect"), vm.EditAutoReconnect, x => vm.EditAutoReconnect = x),
                    vm.EditProtocol != VoxlClient.Core.Storage.DesktopProtocol.Vnc
                        ? Check(T("AllowSelfSigned"), vm.EditIgnoreTlsErrors, x => vm.EditIgnoreTlsErrors = x) : null,
                    Check(T("AddToFavorites"), vm.EditIsFavorite, x => vm.EditIsFavorite = x)))
        };
        content.Key = $"{vm.DialogTabIndex}-{(int)vm.EditProtocol}";
        var sheet = Box("sheet col", Label(vm.DeviceDialogTitle, "heading"),
            protoField,
            Field("HostAddress", vm.EditAddress, x => vm.EditAddress = x, placeholder: vm.AddressPlaceholder),
            Field("Password", vm.EditPassword, x => vm.EditPassword = x, true),
            Box("tabPanel", content, Box("tabStrip row", Tab("TabGeneral", 0), Tab("TabDisplay", 1), Tab("TabConnection", 2))),
            vm.DialogError != null ? Label(vm.DialogError, "error") : null,
            Box("row", Box("fill"), Btn(T("Cancel"), () => vm.CloseDeviceDialogCommand.Execute(null)),
                Btn(vm.DeviceDialogConfirmLabel, () => vm.SaveDeviceCommand.Execute(null), true)));
        return new FocusScope { Trapped = true, Loop = true, Children = [
            Box(_closingSheet ? "overlay dim closing" : "overlay dim", sheet)] };
    }
}
