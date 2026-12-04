using ZeroStart.Core.Localization;
using System.Windows.Input;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using ZeroStart.App.Visuals;
using ZeroStart.Core.Apps;
using ZeroStart.Core.Clipboard;
using ZeroStart.Core.Commands;
using ZeroStart.Core.Files;
using ZeroStart.Core.Home;
using ZeroStart.Core.Search;
using ZeroStart.Core.Settings;
using ZeroStart.Core.Shell;
using ZeroStart.Core.Shortcuts;
using ZeroStart.Core.Snippets;
using ZeroStart.Platform.Identity;
using ZeroStart.Platform.Shell;

namespace ZeroStart.App.ViewModels;

public enum HomeZone { Search, Pinned, Recents, Categories, CategoryGrid }

public enum PanelMode { None, Actions, Power, Rename }

public sealed partial class LauncherViewModel : ObservableObject, IActionHost
{
    private const int GridColumns = 6;
    private const int MaxPinned = 12;
    private const int MaxRecents = 5;
    private const int CategoryColumns = 2;
    private const int DebounceMs = 30;

    private readonly BackendLoader _backend;
    private readonly IAppCatalog _catalog;
    private readonly SettingsStore _settings;
    private readonly IPowerCommands _power;
    private readonly IAppLauncher _launcher;
    private readonly ISettingsLauncher _settingsLauncher;
    private readonly ShortcutMap _map;
    private readonly IShellItemActions _shell;
    private readonly IClipboardWriter _clipboard;
    private readonly FileActions _fileActions;
    private readonly SynchronizationContext? _ui = SynchronizationContext.Current;
    private CancellationTokenSource? _searchCts;
    private bool _shown;
    private readonly int[] _zoneSel = new int[5];
    private List<TileVm> _categoryTiles = [];
    private IReadOnlyList<ActionVm> _panelAll = [];

    private readonly AppearanceService _appearance;
    private readonly RecentFilesReader _recentFiles = new();

    public LauncherViewModel(BackendLoader backend, IAppCatalog catalog, SettingsStore settings,
        IPowerCommands power, IAppLauncher launcher, ISettingsLauncher settingsLauncher, ShortcutMap map,
        AppearanceService appearance, IShellItemActions shell, IClipboardWriter clipboard, FileActions fileActions)
    {
        _shell = shell;
        _clipboard = clipboard;
        _fileActions = fileActions;
        _settingsLauncher = settingsLauncher;
        _appearance = appearance;
        _map = map;
        _prefixChips = BuildPrefixChips();
        _map.Changed += () => _ui?.Post(_ =>
        {
            OnPropertyChanged(nameof(HintsText));
            OnPropertyChanged(nameof(ActionsChip));
            PrefixChip = _map.ChipFor(Text);
            PrefixChips = BuildPrefixChips();
        }, null);
        _backend = backend;
        _catalog = catalog;
        _settings = settings;
        _power = power;
        _launcher = launcher;
        UserName = UserInfo.GetDisplayName();
        Initials = ComputeInitials(UserName);
        LoadAvatar();
        // Precarga única, fuera del hilo UI: archivos recientes, cultura es-AR del saludo y navegador predeterminado (así la primera apertura no paga esos costos).
        _ = Task.Run(() => { _recentFiles.Refresh(); Greeting.DateText(DateTime.Now); DefaultBrowser.GetProgId(); });
        _settings.Changed += _ => _ui?.Post(_ => { if (_shown) RefreshHome(); }, null);
        _catalog.Changed += () => _ui?.Post(_ => { if (_shown) { RefreshHome(); if (IsPinMode) RebuildPinList(true); } }, null);
        // Cambio de tema con la launcher visible: los pinceles de las tarjetas de categoría dependen del tema.
        _appearance.Changed += () => { if (_shown) { RefreshHome(); if (IsPinMode) RebuildPinList(true); } };
    }

    // --- Estado observable -------------------------------------------------------------------------------------

    [ObservableProperty] private string _text = "";
    [ObservableProperty] private string? _prefixChip;
    [ObservableProperty] private bool _isResultsMode;
    [ObservableProperty] private IReadOnlyList<ResultRowVm> _resultRows = [];
    [ObservableProperty] private bool _hasNoResults;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedPreview))]
    private ItemRowVm? _selectedItem;

    /// <summary>Vista previa del item seleccionado (null = el panel de detalle normal).</summary>
    public ResultPreview? SelectedPreview => SelectedItem?.Result.Preview;

    [ObservableProperty] private IReadOnlyList<TileVm> _pinned = [];
    [ObservableProperty] private IReadOnlyList<RecentVm> _recents = [];
    [ObservableProperty] private IReadOnlyList<CategoryVm> _categories = [];
    [ObservableProperty] private string? _openCategory;
    [ObservableProperty] private IReadOnlyList<TileRowVm> _categoryRows = [];
    [ObservableProperty] private TileRowVm? _selectedCategoryRow;
    [ObservableProperty] private HomeZone _activeZone = HomeZone.Search;

    // Modo "Anclar apps" (selector dentro de la launcher, como el drill-in de categoría).
    [ObservableProperty] private bool _isPinMode;
    [ObservableProperty] private IReadOnlyList<SelectableVm> _pinRows = [];
    [ObservableProperty] private PinAppRowVm? _selectedPinRow;
    [ObservableProperty] private bool _pinHasNoResults;
    [ObservableProperty] private int _pinCount;

    [ObservableProperty] private PanelMode _panelMode;
    [ObservableProperty] private string _panelFilter = "";
    [ObservableProperty] private IReadOnlyList<ActionVm> _panelItems = [];

    // Modo "Cambiar nombre" del panel: caja de texto con el nombre actual y el error de validación debajo.
    [ObservableProperty] private string _renameText = "";
    [ObservableProperty] private string? _renameError;

    // Inicio: saludo, chips de prefijos, anclados o sugeridos, color de la categoría abierta.
    [ObservableProperty] private string _greetingText = "";
    [ObservableProperty] private string _dateText = "";
    [ObservableProperty] private IReadOnlyList<PrefixChipVm> _prefixChips;
    [ObservableProperty] private bool _isSuggestions;
    [ObservableProperty] private IconRef? _openCategoryIcon;
    [ObservableProperty] private System.Windows.Media.Brush? _openCategoryBrush;

    public string PinnedTitle => IsSuggestions ? L.T("Sugeridos para anclar", "Suggested to pin") : L.T("Anclados", "Pinned");

    partial void OnIsSuggestionsChanged(bool value) => OnPropertyChanged(nameof(PinnedTitle));

    public string UserName { get; }
    public string Initials { get; }

    /// <summary>Foto de la cuenta de Windows (null: quedan las iniciales). Se lee una sola vez, en el pool.</summary>
    [ObservableProperty] private System.Windows.Media.ImageSource? _avatar;

    private const double AvatarDip = 22;

    private void LoadAvatar()
    {
        var ui = _ui;
        _ = Task.Run(() =>
        {
            try
            {
                var path = UserInfo.GetAccountPicturePath(AvatarDip);
                if (path is null) return;
                var bmp = new System.Windows.Media.Imaging.BitmapImage();
                bmp.BeginInit();
                bmp.UriSource = new Uri(path);
                bmp.DecodePixelWidth = 64;
                bmp.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
                bmp.EndInit();
                bmp.Freeze();
                ui?.Post(_ => Avatar = bmp, null);
            }
            catch { /* quedan las iniciales */ }
        });
    }
    public bool IsSearchZone => ActiveZone == HomeZone.Search;
    public bool IsCategoryView => OpenCategory is not null;
    public bool ShowHomeContent => !IsCategoryView && !IsPinMode;
    public bool IsSubView => IsCategoryView || IsPinMode;
    public string SearchPlaceholder => IsPinMode ? L.T("Filtrar apps…", "Filter apps…") : L.T("Buscar apps, archivos, comandos…", "Search apps, files, commands…");
    public string PinCountText => L.T($"{PinCount} de {MaxPinned} anclados", $"{PinCount} of {MaxPinned} pinned");
    public bool PinAtMax => PinCount >= MaxPinned;
    public string PinLimitText => L.T($"Llegaste al máximo de {MaxPinned}. Desanclá una para sumar otra.", $"You reached the maximum of {MaxPinned}. Unpin one to add another.");
    public bool IsPanelOpen => PanelMode != PanelMode.None;
    public bool PanelShowFilter => PanelMode == PanelMode.Actions;
    public bool PanelShowList => PanelMode is PanelMode.Actions or PanelMode.Power;
    public bool PanelShowRename => PanelMode == PanelMode.Rename;
    public string PanelTitle => PanelMode switch { PanelMode.Power => L.T("Energía", "Power"), PanelMode.Rename => L.T("Cambiar nombre", "Rename"), _ => L.T("Acciones", "Actions") };
    /// <summary>Chip del atajo del panel de acciones (el efectivo, p. ej. "Ctrl K").</summary>
    public string ActionsChip => ActionVm.FormatShortcut(_map.For(ShortcutIds.LauncherActions)) ?? "";
    /// <summary>Aviso corto (2 s) que reemplaza a los atajos del footer.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FooterText))]
    private string? _notice;

    public string FooterText => Notice ?? HintsText;

    public string HintsText => IsPinMode
        ? L.T("↑↓ Mover  ·  ↵ Anclar/Desanclar  ·  Esc Volver", "↑↓ Move  ·  ↵ Pin/Unpin  ·  Esc Back")
        : IsExploring
        ? ExploreHints()
        : IsResultsMode
        ? L.T($"↑↓ Mover  ·  ↵ Abrir  ·  {ActionsChip} Acciones  ·  Esc Limpiar", $"↑↓ Move  ·  ↵ Open  ·  {ActionsChip} Actions  ·  Esc Clear")
        : L.T($"↵ Abrir  ·  {ActionsChip} Acciones", $"↵ Open  ·  {ActionsChip} Actions");

    private string ExploreHints()
    {
        // Entrar: el atajo efectivo de "Explorar en ZeroStart" (Tab por defecto); sin atajo asignado no se anuncia.
        string? enter = ActionVm.FormatShortcut(_map.Optional(ShortcutIds.FileExplore));
        return enter is null
            ? L.T("↵ Abrir  ·  ⌫ Subir  ·  Esc Salir", "↵ Open  ·  ⌫ Up  ·  Esc Exit")
            : L.T($"↵ Abrir  ·  {enter} Entrar  ·  ⌫ Subir  ·  Esc Salir", $"↵ Open  ·  {enter} Enter folder  ·  ⌫ Up  ·  Esc Exit");
    }

    /// <summary>¿La tecla/modificadores coinciden con el atajo efectivo <paramref name="id"/>?</summary>
    public bool IsShortcut(string id, Key key, ModifierKeys mods) =>
        ActionVm.TryConvert(_map.For(id), out var k, out var m) && k == key && m == mods;

    /// <summary>Hay que ocultar la ventana (acción ejecutada).</summary>
    public event Action? HideRequested;
    /// <summary>Botón de configuración: oculta el launcher y abre la ventana de configuración.</summary>
    public void RequestSettings()
    {
        HideRequested?.Invoke();
        _settingsLauncher.Open();
    }

    partial void OnActiveZoneChanged(HomeZone value) => OnPropertyChanged(nameof(IsSearchZone));

    public string? OpenCategoryDisplay => OpenCategory is { } oc ? ZeroStart.Core.Apps.Categories.DisplayName(oc) : null;

    partial void OnOpenCategoryChanged(string? value)
    {
        OnPropertyChanged(nameof(OpenCategoryDisplay));
        OnPropertyChanged(nameof(IsCategoryView));
        OnPropertyChanged(nameof(ShowHomeContent));
        OnPropertyChanged(nameof(IsSubView));
    }

    partial void OnIsPinModeChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowHomeContent));
        OnPropertyChanged(nameof(IsSubView));
        OnPropertyChanged(nameof(SearchPlaceholder));
        OnPropertyChanged(nameof(HintsText));
    }

    partial void OnPinCountChanged(int value)
    {
        OnPropertyChanged(nameof(PinCountText));
        OnPropertyChanged(nameof(PinAtMax));
    }

    partial void OnPanelModeChanged(PanelMode value)
    {
        OnPropertyChanged(nameof(IsPanelOpen));
        OnPropertyChanged(nameof(PanelShowFilter));
        OnPropertyChanged(nameof(PanelShowList));
        OnPropertyChanged(nameof(PanelShowRename));
        OnPropertyChanged(nameof(PanelTitle));
    }

    partial void OnIsResultsModeChanged(bool value) => OnPropertyChanged(nameof(HintsText));

    // El footer muestra HintsText salvo que haya un aviso: avisar a FooterText cada vez que cambian los atajos.
    protected override void OnPropertyChanged(System.ComponentModel.PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName == nameof(HintsText)) base.OnPropertyChanged(new System.ComponentModel.PropertyChangedEventArgs(nameof(FooterText)));
    }

    // --- Mostrar / ocultar -------------------------------------------------------------------------------------

    public void OnShown()
    {
        _shown = true;
        RefreshClock();
        ScheduleClock();
        RefreshHome();
        // Archivos recientes: se revisa la carpeta en el pool (un stat; relee solo si cambió) y, si hay novedades, se rearman los Recientes.
        _ = Task.Run(() => _recentFiles.Refresh()).ContinueWith(t =>
        {
            if (t.IsCompletedSuccessfully && t.Result)
                _ui?.Post(_ => { if (_shown) RebuildRecents(); }, null);
        }, TaskScheduler.Default);
    }

    // --- Reloj del saludo: UN timer de un solo disparo al próximo cambio de minuto, solo con la ventana visible ---

    private DispatcherTimer? _clock;

    private void RefreshClock()
    {
        var now = DateTime.Now;
        GreetingText = Greeting.Compose(now, UserName);
        DateText = Greeting.DateText(now);
    }

    private void ScheduleClock()
    {
        _clock ??= CreateClock();
        _clock.Stop();
        _clock.Interval = TimeSpan.FromMilliseconds(Greeting.MillisecondsToNextMinute(DateTime.Now) + 15);
        _clock.Start();
    }

    private DispatcherTimer CreateClock()
    {
        var t = new DispatcherTimer(DispatcherPriority.Background);
        t.Tick += (_, _) =>
        {
            t.Stop(); // un solo disparo: se reprograma recién si la ventana sigue visible
            if (!_shown) return;
            RefreshClock();
            ScheduleClock();
        };
        return t;
    }

    /// <summary>Libera todo lo transitorio: texto, resultados, categoría abierta y paneles.</summary>
    public void OnHidden()
    {
        _shown = false;
        _clock?.Stop(); // en reposo no hay timer
        IsPinMode = false; // el modo no se recuerda al volver a abrir
        PinRows = [];
        SelectedPinRow = null;
        PinHasNoResults = false;
        CancelConfirm();
        _searchCts?.Cancel();
        _noticeTimer?.Stop();
        Notice = null;
        _renameAction = null;
        RenameError = null;
        PanelMode = PanelMode.None;
        PanelFilter = "";
        PanelItems = _panelAll = [];
        IsExploring = false;
        ReleaseExplore();
        NoResultsText = DefaultNoResultsText;
        Text = "";
        ResultRows = [];
        SelectedItem = null;
        HasNoResults = false;
        OpenCategory = null;
        CategoryRows = [];
        _categoryTiles = [];
        SelectedCategoryRow = null;
        Pinned = [];
        Recents = [];
        Categories = [];
        ActiveZone = HomeZone.Search;
        Array.Clear(_zoneSel);
    }

    // --- Búsqueda ----------------------------------------------------------------------------------------------

    partial void OnTextChanged(string value)
    {
        CancelConfirm();
        if (IsPinMode)
        {
            // Modo Anclar: la búsqueda solo filtra la lista de apps (sin prefijos ni otros providers).
            PrefixChip = null;
            RebuildPinList(false);
            return;
        }
        PrefixChip = _map.ChipFor(value);
        IsResultsMode = value.Length > 0;
        _searchCts?.Cancel();
        if (value.Length == 0)
        {
            IsExploring = false;
            ReleaseExplore();
            NoResultsText = DefaultNoResultsText;
            ResultRows = [];
            SelectedItem = null;
            HasNoResults = false;
            return;
        }
        if (ActiveZone != HomeZone.Search) SetZone(HomeZone.Search);
        var cts = _searchCts = new CancellationTokenSource();
        if (ExplorePath.TryParse(value, out var target))
        {
            // Modo exploración: el texto es una ruta de carpeta, se lista su contenido en vez de buscar.
            IsExploring = true;
            _ = ExploreAsync(target, cts.Token);
            return;
        }
        IsExploring = false;
        ReleaseExplore();
        NoResultsText = DefaultNoResultsText;
        _ = SearchAsync(value, cts.Token);
    }

    private async Task SearchAsync(string text, CancellationToken ct)
    {
        try
        {
            await Task.Delay(DebounceMs, ct);
            var backend = await _backend.Ready;
            ct.ThrowIfCancellationRequested();
            long t0 = PerfLog.Enabled ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
            var rows = await Task.Run(async () =>
            {
                var res = await backend.Engine.SearchAsync(text, ct).ConfigureAwait(false);
                return BuildRows(res);
            }, ct);
            ct.ThrowIfCancellationRequested();

            long t1 = PerfLog.Enabled ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
            ResultRows = rows;
            HasNoResults = rows.Count == 0;
            SelectedItem = null;
            foreach (var r in rows)
                if (r is ItemRowVm item) { Select(item); break; }
            if (PerfLog.Enabled)
                PerfLog.Write($"search \"{text}\" rows={rows.Count} engine={System.Diagnostics.Stopwatch.GetElapsedTime(t0, t1).TotalMilliseconds:F1} ms ui-apply={System.Diagnostics.Stopwatch.GetElapsedTime(t1).TotalMilliseconds:F1} ms");
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine("Search: " + ex);
        }
    }

    private List<ResultRowVm> BuildRows(SearchResults res)
    {
        var rows = new List<ResultRowVm>(res.Items.Count + res.Sections.Count);
        foreach (var section in res.Sections)
        {
            if (section.Items.Count == 0) continue;
            bool calc = section.Name == SearchSections.Calculator;
            if (!calc) rows.Add(new HeaderRowVm(section.Name));
            foreach (var r in section.Items)
            {
                var actions = BuildActions(r);
                rows.Add(calc ? new CalcRowVm(r, actions) : new ItemRowVm(r, actions));
            }
        }
        return rows;
    }

    /// <param name="inExplore">Fila de la exploración: en una carpeta Enter entra (no es "Abrir"), así que Abrir pasa a ser Ctrl+Enter.</param>
    private List<ActionVm> BuildActions(SearchResult r, bool inExplore = false)
    {
        var list = new List<ActionVm>(r.Actions.Count + 1);
        // Ctrl+Enter: la acción marcada como secundaria o, si ninguna, la segunda.
        bool exploreFolder = inExplore && r.FolderPath is not null;
        int secondary = exploreFolder ? 0 : SecondaryIndex(r);
        for (int i = 0; i < r.Actions.Count; i++)
        {
            var a = r.Actions[i];
            string? chip = i == 0 ? "↵" : ActionVm.FormatShortcut(a.Shortcut) ?? (i == secondary ? ActionVm.FormatShortcut(_map.For(ShortcutIds.LauncherSecondary)) : null);
            if (exploreFolder)
            {
                string? secondaryChip = ActionVm.FormatShortcut(_map.For(ShortcutIds.LauncherSecondary));
                chip = i == 0 ? secondaryChip
                    : a.Title == FileActions.ExploreTitle ? ActionVm.FormatShortcut(a.Shortcut) ?? "↵"
                    : ActionVm.FormatShortcut(a.Shortcut);
            }
            list.Add(new ActionVm(r.Id, r.Section, a.Title, chip, a.Execute, a.Destructive, false, a.Shortcut, a.Group, a.After, a.Edit, i == secondary));
        }
        if (r.Id.StartsWith("app:", StringComparison.Ordinal))
        {
            var pinned = _settings.Current.Pinned;
            bool isPinned = pinned.Contains(r.Id);
            if (isPinned || pinned.Count < MaxPinned)
            {
                // Única fuente de Anclar/Desanclar (el provider de apps no lo agrega: también aplica a la vista Inicio).
                // Va en el grupo 1, antes de "Mover a categoría…" (o del primer grupo posterior al de Abrir).
                int at = list.FindIndex(x => x.Group > 0);
                if (at < 0) at = list.Count;
                list.Insert(at, new ActionVm(null, null, isPinned ? L.T("Desanclar", "Unpin") : L.T("Anclar", "Pin"), ActionVm.FormatShortcut(_map.For(ShortcutIds.ItemPin)),
                    _ => { TogglePin(r.Id); return Task.CompletedTask; }, false, true, _map.For(ShortcutIds.ItemPin), group: 1));
            }
        }
        return list;
    }

    private static int SecondaryIndex(SearchResult r)
    {
        for (int i = 0; i < r.Actions.Count; i++)
            if (r.Actions[i].Secondary) return i;
        return 1;
    }

    private void Select(ItemRowVm? item)
    {
        if (ReferenceEquals(SelectedItem, item)) return;
        CancelConfirm();
        if (SelectedItem is { } old) old.IsSelected = false;
        SelectedItem = item;
        if (item is not null) item.IsSelected = true;
    }

    /// <summary>Hover del mouse sobre una fila de resultados.</summary>
    public void SelectRow(ItemRowVm item) => Select(item);

    // --- Home: datos -------------------------------------------------------------------------------------------

    private AppSettings Settings => _settings.Current;

    private string EffectiveCategory(AppEntry app) =>
        Settings.CategoryOverrides.TryGetValue(app.Id, out var c) && !string.IsNullOrWhiteSpace(c) ? c : app.Category;

    private void RefreshHome()
    {
        if (IsPinMode) { SyncPinStates(); return; }
        var zone = ActiveZone;
        var apps = _catalog.Apps;
        var byId = new Dictionary<string, AppEntry>(apps.Count, StringComparer.Ordinal);
        foreach (var a in apps) byId[a.Id] = a;

        var pinned = new List<TileVm>(MaxPinned + 1);
        foreach (var id in Settings.Pinned)
        {
            if (pinned.Count >= MaxPinned) break;
            if (byId.TryGetValue(id, out var app)) pinned.Add(new TileVm(app));
        }
        if (pinned.Count == 0)
        {
            // Sin anclados: sugeridos para anclar (frecencia o apps comunes) + el tile "Anclar".
            foreach (var app in SuggestedApps(apps)) pinned.Add(new TileVm(app, isSuggestion: true));
            IsSuggestions = true;
        }
        else IsSuggestions = false;
        if (pinned.Count < MaxPinned) pinned.Add(new TileVm(null));
        Pinned = pinned;

        RebuildRecents(byId);

        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var a in apps)
        {
            string c = EffectiveCategory(a);
            counts[c] = counts.GetValueOrDefault(c) + 1;
        }
        var hidden = new HashSet<string>(Settings.HiddenCategories, StringComparer.OrdinalIgnoreCase);
        var ordered = CategoryOrdering.Effective(Settings.CategoryOrder, counts.Keys);
        bool dark = _appearance.IsDark;
        var cats = new List<CategoryVm>();
        foreach (var n in ordered)
            if (!hidden.Contains(n) && counts.TryGetValue(n, out int cnt) && cnt > 0) cats.Add(new CategoryVm(n, cnt, dark));
        Categories = cats;

        if (OpenCategory is { } open) BuildCategoryGrid(open);

        // Conserva la zona activa y su selección si aún es válida.
        if (zone == HomeZone.CategoryGrid && OpenCategory is null) zone = HomeZone.Categories;
        SetZone(CountOf(zone) > 0 ? zone : HomeZone.Search);
    }

    private IReadOnlyList<AppEntry> SuggestedApps(IReadOnlyList<AppEntry> apps)
    {
        Func<string, double> boost = _backend.Ready.IsCompletedSuccessfully
            ? _backend.Ready.Result.Frecency.Boost
            : static _ => 0;
        // El navegador predeterminado solo se consulta si hace falta (sin frecencia suficiente).
        var browser = Suggestions.BrowserNamesFor(DefaultBrowser.GetProgId());
        return Suggestions.Pick(apps, boost, browser);
    }

    /// <summary>Recientes: apps (frecencia) y archivos recientes de Windows mezclados por fecha. Hasta 5.</summary>
    private void RebuildRecents(Dictionary<string, AppEntry>? byId = null)
    {
        if (byId is null)
        {
            byId = new Dictionary<string, AppEntry>(StringComparer.Ordinal);
            foreach (var a in _catalog.Apps) byId[a.Id] = a;
        }
        var appCands = new List<RecentCandidate>(MaxRecents);
        if (_backend.Ready.IsCompletedSuccessfully)
        {
            foreach (var (id, at) in _backend.Ready.Result.Frecency.Recent(MaxRecents * 5))
            {
                if (appCands.Count >= MaxRecents) break;
                if (byId.TryGetValue(id, out var app)) appCands.Add(new RecentCandidate(RecentKind.App, id, app.Name, at));
            }
        }
        var files = _recentFiles.Snapshot ?? [];
        var fileByPath = new Dictionary<string, RecentFile>(files.Count, StringComparer.OrdinalIgnoreCase);
        var fileCands = new List<RecentCandidate>(files.Count);
        foreach (var f in files)
        {
            fileByPath[f.LnkPath] = f;
            fileCands.Add(new RecentCandidate(RecentKind.File, f.LnkPath, f.Name, f.At));
        }

        var now = DateTimeOffset.UtcNow;
        var recents = new List<RecentVm>(MaxRecents);
        foreach (var c in RecentsMixer.Mix(appCands, fileCands, MaxRecents))
        {
            string when = RelativeTime.Format(c.At, now);
            if (c.Kind == RecentKind.App) recents.Add(new RecentVm(byId[c.Key], when));
            else recents.Add(new RecentVm(fileByPath[c.Key], when));
        }
        var zone = ActiveZone;
        int sel = _zoneSel[(int)HomeZone.Recents];
        Recents = recents;
        if (zone == HomeZone.Recents)
        {
            if (recents.Count > 0) SetZone(HomeZone.Recents, Math.Min(sel, recents.Count - 1));
            else SetZone(HomeZone.Search);
        }
    }

    private IReadOnlyList<PrefixChipVm> BuildPrefixChips()
    {
        // Orden del Inicio: Archivos, Calcular, Portapapeles, Ventanas, Comandos, Snippets (prefijos efectivos de ShortcutMap).
        (string Id, string Name, string Glyph)[] defs =
        [
            (ShortcutIds.PrefixFiles, L.T("Archivos", "Files"), "E8A5"),
            (ShortcutIds.PrefixCalculator, L.T("Calcular", "Calculate"), "E8EF"),
            (ShortcutIds.PrefixClipboard, L.T("Portapapeles", "Clipboard"), "E77F"),
            (ShortcutIds.PrefixWindows, L.T("Ventanas", "Windows"), "E8A7"),
            (ShortcutIds.PrefixCommands, L.T("Comandos", "Commands"), "E756"),
            (ShortcutIds.PrefixSnippets, L.T("Snippets", "Snippets"), "E943"),
        ];
        var list = new List<PrefixChipVm>(defs.Length);
        foreach (var (id, name, glyph) in defs)
            list.Add(new PrefixChipVm(name, IconRef.FromGlyph(glyph), _map.Prefix(id)));
        return list;
    }

    /// <summary>Clic en un chip de prefijo: escribe el prefijo en la búsqueda y deja el foco ahí.</summary>
    public void InsertPrefix(PrefixChipVm chip)
    {
        if (IsPanelOpen) ClosePanel();
        Text = chip.Insert;
        FocusSearchRequested?.Invoke();
    }

    private void BuildCategoryGrid(string category)
    {
        var tiles = _catalog.Apps
            .Where(a => string.Equals(EffectiveCategory(a), category, StringComparison.OrdinalIgnoreCase))
            .OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(a => new TileVm(a))
            .ToList();
        _categoryTiles = tiles;
        var rows = new List<TileRowVm>((tiles.Count + GridColumns - 1) / GridColumns);
        for (int i = 0; i < tiles.Count; i += GridColumns)
            rows.Add(new TileRowVm(tiles.GetRange(i, Math.Min(GridColumns, tiles.Count - i))));
        CategoryRows = rows;
    }

    // --- Zonas y selección en Inicio ---------------------------------------------------------------------------

    private IReadOnlyList<SelectableVm> Items(HomeZone z) => z switch
    {
        HomeZone.Pinned => Pinned,
        HomeZone.Recents => Recents,
        HomeZone.Categories => Categories,
        HomeZone.CategoryGrid => _categoryTiles,
        _ => [],
    };

    private int CountOf(HomeZone z) => z == HomeZone.Search ? 1 : Items(z).Count;

    private void ClearHomeSelection()
    {
        foreach (var z in new[] { HomeZone.Pinned, HomeZone.Recents, HomeZone.Categories, HomeZone.CategoryGrid })
            foreach (var i in Items(z)) i.IsSelected = false;
    }

    private void SetZone(HomeZone zone, int index = -1)
    {
        ClearHomeSelection();
        ActiveZone = zone;
        if (zone == HomeZone.Search) { SelectedCategoryRow = null; return; }
        var items = Items(zone);
        if (items.Count == 0) { ActiveZone = HomeZone.Search; return; }
        if (index < 0) index = _zoneSel[(int)zone];
        index = Math.Clamp(index, 0, items.Count - 1);
        _zoneSel[(int)zone] = index;
        items[index].IsSelected = true;
        if (zone == HomeZone.CategoryGrid) SelectedCategoryRow = CategoryRows[index / GridColumns];
    }

    private int Sel => _zoneSel[(int)ActiveZone];

    private HomeZone FirstNonEmptyZoneFrom(params HomeZone[] zones)
    {
        foreach (var z in zones) if (Items(z).Count > 0) return z;
        return HomeZone.Search;
    }

    /// <summary>Tab / Shift+Tab: rota entre búsqueda, anclados, recientes y categorías.</summary>
    public void CycleZone(bool backwards)
    {
        if (IsResultsMode || IsSubView) return;
        HomeZone[] order = [HomeZone.Search, HomeZone.Pinned, HomeZone.Recents, HomeZone.Categories];
        int cur = Array.IndexOf(order, ActiveZone);
        for (int step = 1; step <= order.Length; step++)
        {
            var z = order[((cur + (backwards ? -step : step)) % order.Length + order.Length) % order.Length];
            if (CountOf(z) > 0) { SetZone(z); return; }
        }
    }

    /// <summary>↑ (delta -1) o ↓ (delta +1). Devuelve true si la tecla se consumió.</summary>
    public bool MoveVertical(int delta)
    {
        if (IsPinMode) return MovePin(delta);
        if (IsResultsMode) return MoveResult(delta);
        switch (ActiveZone)
        {
            case HomeZone.Search:
                if (delta > 0) SetZone(FirstNonEmptyZoneFrom(HomeZone.Pinned, HomeZone.Recents, HomeZone.Categories), 0);
                return true;
            case HomeZone.Pinned:
            {
                int n = Pinned.Count, i = Sel;
                if (delta < 0) { if (i - GridColumns >= 0) SetZone(HomeZone.Pinned, i - GridColumns); else SetZone(HomeZone.Search); }
                else if (i + GridColumns < n) SetZone(HomeZone.Pinned, i + GridColumns);
                else if (i / GridColumns < (n - 1) / GridColumns) SetZone(HomeZone.Pinned, n - 1);
                else
                {
                    var next = FirstNonEmptyZoneFrom(HomeZone.Recents, HomeZone.Categories);
                    if (next != HomeZone.Search) SetZone(next, 0);
                }
                return true;
            }
            case HomeZone.Recents:
            case HomeZone.Categories:
            {
                // Recientes: lista vertical (±1). Categorías: grilla de 2 columnas (±2 y, en la última fila incompleta, al último).
                int step = ActiveZone == HomeZone.Categories ? CategoryColumns : 1;
                int count = Items(ActiveZone).Count;
                int i = Sel + delta * step;
                if (i >= 0 && i < count) SetZone(ActiveZone, i);
                else if (i < 0)
                {
                    int last = Pinned.Count == 0 ? 0 : ((Pinned.Count - 1) / GridColumns) * GridColumns;
                    SetZone(Pinned.Count > 0 ? HomeZone.Pinned : HomeZone.Search, last);
                }
                else if (step > 1 && Sel / step < (count - 1) / step) SetZone(ActiveZone, count - 1);
                return true;
            }
            case HomeZone.CategoryGrid:
            {
                int i = Sel + delta * GridColumns;
                if (i >= 0 && i < _categoryTiles.Count) SetZone(HomeZone.CategoryGrid, i);
                else if (delta > 0 && Sel / GridColumns < (_categoryTiles.Count - 1) / GridColumns)
                    SetZone(HomeZone.CategoryGrid, _categoryTiles.Count - 1);
                return true;
            }
        }
        return false;
    }

    /// <summary>← (-1) / → (+1). Devuelve false si la tecla debe pasar al TextBox (mover el cursor).</summary>
    public bool MoveHorizontal(int delta)
    {
        if (IsPinMode) return false;
        if (IsResultsMode) return false;
        switch (ActiveZone)
        {
            case HomeZone.Pinned:
            case HomeZone.CategoryGrid:
            {
                int i = Sel + delta;
                if (i >= 0 && i < Items(ActiveZone).Count) SetZone(ActiveZone, i);
                return true;
            }
            case HomeZone.Recents when delta > 0 && Categories.Count > 0:
                // Misma fila visual: la fila r de Recientes queda frente a la tarjeta de la fila r (primera columna).
                SetZone(HomeZone.Categories, Math.Min(Sel * CategoryColumns, Categories.Count - 1));
                return true;
            case HomeZone.Categories:
            {
                // Grilla de 2 columnas: ← / → dentro de la fila; desde la primera columna, ← pasa a Recientes.
                int col = Sel % CategoryColumns;
                if (delta > 0)
                {
                    if (col + 1 < CategoryColumns && Sel + 1 < Categories.Count) SetZone(HomeZone.Categories, Sel + 1);
                }
                else if (col > 0) SetZone(HomeZone.Categories, Sel - 1);
                else if (Recents.Count > 0) SetZone(HomeZone.Recents, Math.Min(Sel / CategoryColumns, Recents.Count - 1));
                return true;
            }
            case HomeZone.Recents:
                return true;
        }
        return false;
    }

    private bool MoveResult(int delta)
    {
        var rows = ResultRows;
        if (rows.Count == 0) return true;
        int cur = SelectedItem is null ? -1 : IndexOfRow(rows, SelectedItem);
        for (int i = cur + delta; i >= 0 && i < rows.Count; i += delta)
        {
            if (rows[i] is ItemRowVm item) { Select(item); break; }
        }
        return true;
    }

    private static int IndexOfRow(IReadOnlyList<ResultRowVm> rows, ResultRowVm row)
    {
        for (int i = 0; i < rows.Count; i++) if (ReferenceEquals(rows[i], row)) return i;
        return -1;
    }

    // --- Categoría ---------------------------------------------------------------------------------------------

    public void OpenCategoryByName(string name)
    {
        var set = CategoryBrushes.For(name, _appearance.IsDark);
        OpenCategoryIcon = IconRef.FromGlyph(ZeroStart.Core.Apps.Categories.GlyphFor(name));
        OpenCategoryBrush = set.Foreground;
        OpenCategory = name;
        BuildCategoryGrid(name);
        SetZone(HomeZone.CategoryGrid, 0);
    }

    public void CloseCategory()
    {
        if (OpenCategory is null) return;
        string name = OpenCategory;
        OpenCategory = null;
        CategoryRows = [];
        _categoryTiles = [];
        SelectedCategoryRow = null;
        int idx = Categories.ToList().FindIndex(c => c.Name == name);
        SetZone(Categories.Count > 0 ? HomeZone.Categories : HomeZone.Search, Math.Max(0, idx));
    }

    // --- Activación y acciones ---------------------------------------------------------------------------------

    private SearchResult MakeAppResult(AppEntry app) => new(app.Id, app.Name, app.Category, app.Icon, "Apps", 1.0,
        AppsProvider.BuildActions(app, _launcher, _settingsLauncher, _map, _shell, _clipboard));

    /// <summary>Enter (secondary=false) o Ctrl+Enter (secondary=true).</summary>
    public void ActivateSelected(bool secondary)
    {
        if (IsPinMode)
        {
            if (!secondary && SelectedPinRow is { } pr) TogglePinRow(pr);
            return;
        }
        if (IsResultsMode)
        {
            if (SelectedItem is not { } item) return;
            // Con una acción esperando confirmación (Eliminar por atajo), Enter la confirma.
            if (!secondary && _confirming is { } pending) { RunAction(pending); return; }
            if (!secondary && TryEnterFolderOnEnter()) return;
            if (!secondary) { if (item.Actions.Count > 0) RunAction(item.Actions[0]); return; }
            if (item.Actions.FirstOrDefault(x => x.Secondary) is { } second) RunAction(second);
            return;
        }
        if (secondary) return;
        switch (ActiveZone)
        {
            case HomeZone.Pinned when Pinned[Sel] is { } t: ActivateTile(t); break;
            case HomeZone.CategoryGrid when _categoryTiles.Count > 0: ActivateTile(_categoryTiles[Sel]); break;
            case HomeZone.Recents when Recents.Count > 0: ActivateRecent(Recents[Sel]); break;
            case HomeZone.Categories when Categories.Count > 0: OpenCategoryByName(Categories[Sel].Name); break;
        }
    }

    public event Action? FocusSearchRequested;

    public void ActivateTile(TileVm tile)
    {
        if (tile.App is { } app) LaunchApp(app);
        else EnterPinMode();
    }

    public void ActivateRecent(RecentVm r)
    {
        if (r.App is { } app) LaunchApp(app);
        else if (r.File is { } file)
        {
            // Archivo reciente de Windows: se abre el .lnk por shell (sin frecencia).
            HideRequested?.Invoke();
            _ = Task.Run(() =>
            {
                try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(file.LnkPath) { UseShellExecute = true })?.Dispose(); }
                catch (Exception ex) { System.Diagnostics.Debug.WriteLine("Abrir reciente: " + ex); }
            });
        }
    }

    public void LaunchApp(AppEntry app)
    {
        var r = MakeAppResult(app);
        RunAction(BuildActions(r)[0]);
    }

    public void OpenPinned(int n)
    {
        int i = 0;
        foreach (var id in Settings.Pinned)
        {
            if (i++ != n) continue;
            foreach (var a in _catalog.Apps) if (a.Id == id) { LaunchApp(a); return; }
            return;
        }
    }

    /// <summary>Registra frecuencia, oculta la ventana y recién ahí ejecuta.</summary>
    public void RunAction(ActionVm a)
    {
        if (a.Edit is not null) { BeginRename(a); return; }
        if (NeedsConfirmation(a)) return;
        RunConfirmed(a);
    }

    // --- Confirmación de acciones destructivas -----------------------------------------------------------------

    private const int ConfirmWindowMs = 3000;
    private ActionVm? _confirming;
    private ItemRowVm? _confirmingRow;
    private CancellationTokenSource? _confirmCts;

    private static bool SameAction(ActionVm x, ActionVm y) =>
        ReferenceEquals(x, y) || (x.ResultId == y.ResultId && x.Title == y.Title && x.Section == y.Section);

    /// <summary>
    /// Primera pulsación sobre una acción destructiva: pasa a estado "confirmar" por 3 s y no ejecuta (devuelve true).
    /// Segunda pulsación sobre la misma acción dentro de la ventana: devuelve false y se ejecuta.
    /// </summary>
    private bool NeedsConfirmation(ActionVm a)
    {
        if (!a.Destructive) return false;
        if (_confirming is not null && SameAction(_confirming, a)) { CancelConfirm(); return false; }
        CancelConfirm();
        _confirming = a;
        a.IsConfirming = true;
        if (IsResultsMode && SelectedItem is { } row && row.Actions.Any(x => ReferenceEquals(x, a)))
        {
            _confirmingRow = row;
            row.IsConfirming = true;
        }
        var cts = _confirmCts = new CancellationTokenSource();
        _ = Task.Delay(ConfirmWindowMs, cts.Token).ContinueWith(t =>
        {
            if (t.IsCanceled) return;
            _ui?.Post(_ => { if (ReferenceEquals(_confirmCts, cts)) CancelConfirm(); }, null);
        }, TaskScheduler.Default);
        return true;
    }

    /// <summary>Cancela la confirmación pendiente (otra tecla, cambio de selección, cierre del panel, ocultar).</summary>
    public void CancelConfirm()
    {
        if (_confirming is null) return;
        _confirmCts?.Cancel();
        _confirmCts = null;
        _confirming.IsConfirming = false;
        _confirming = null;
        if (_confirmingRow is not null) { _confirmingRow.IsConfirming = false; _confirmingRow = null; }
    }

    private void RunConfirmed(ActionVm a)
    {
        // Las que se quedan abiertas (avisos, menú real de Windows, eliminar) no cuentan como uso del elemento.
        if (a.After != AfterAction.Hide)
        {
            _ = ExecuteSafe(a, then: a.After == AfterAction.Refresh ? RefreshAfterAction : null);
            return;
        }
        if (a.ResultId is { } id && a.Section != SearchSections.Calculator && a.Section != ClipboardProvider.SectionName
            && a.Section != SnippetsProvider.SectionName)
        {
            if (_backend.Ready.IsCompletedSuccessfully) _backend.Ready.Result.Frecency.Record(id);
            else _ = _backend.Ready.ContinueWith(t => { if (t.IsCompletedSuccessfully) t.Result.Frecency.Record(id); });
        }
        // En el modo Anclar, Anclar/Desanclar (acción extra) alterna en el lugar sin cerrar la launcher.
        if (IsPinMode && a.IsExtra) { _ = ExecuteSafe(a); return; }
        HideRequested?.Invoke();
        _ = ExecuteSafe(a);
    }

    private async Task ExecuteSafe(ActionVm a, Action? then = null)
    {
        try
        {
            await a.Execute(new ActionContext(this));
            then?.Invoke();
        }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"Acción '{a.Title}': {ex}"); }
    }

    /// <summary>Tras renombrar o eliminar: vuelve a buscar con el mismo texto o rearma el Inicio (recientes).</summary>
    private void RefreshAfterAction()
    {
        if (!_shown) return;
        if (IsResultsMode && Text.Length > 0)
        {
            _searchCts?.Cancel();
            var cts = _searchCts = new CancellationTokenSource();
            if (IsExploring && ExplorePath.TryParse(Text, out var target))
            {
                _folder = null; // el contenido cambió (renombrar, eliminar): se vuelve a enumerar
                _ = ExploreAsync(target, cts.Token);
            }
            else _ = SearchAsync(Text, cts.Token);
        }
        else RefreshHome();
    }

    /// <summary>Atajos de las acciones del elemento seleccionado (Ctrl+Shift+Enter, Ctrl+O...).</summary>
    public bool TryRunShortcut(Key key, ModifierKeys mods)
    {
        bool functionKey = key is >= Key.F1 and <= Key.F24 || key == Key.Tab; // Tab: "Explorar en ZeroStart"
        if (mods == ModifierKeys.None && key != Key.Enter && !functionKey) return false;
        // Una acción destructiva esperando confirmación: Enter la ejecuta (en vez de la acción por defecto).
        if (key == Key.Enter && mods == ModifierKeys.None && _confirming is { } pending) { RunAction(pending); return true; }
        if (key == Key.Enter && mods == ModifierKeys.None && TryEnterFolderOnEnter()) return true; // en la exploración, Enter sobre una carpeta entra
        var actions = CurrentActions();
        foreach (var a in actions)
        {
            if (a.Key is { } k && k == key && a.Mods == mods) { RunAction(a); return true; }
        }
        return false;
    }

    private IReadOnlyList<ActionVm> CurrentActions()
    {
        if (IsPinMode) return SelectedPinRow?.App is { } pa ? BuildActions(MakeAppResult(pa)) : [];
        if (IsResultsMode) return SelectedItem?.Actions ?? [];
        if (CurrentHomeApp() is { } app) return BuildActions(MakeAppResult(app));
        if (ActiveZone == HomeZone.Recents && Recents.Count > Sel && Recents[Sel].File is { } file) return RecentFileActions(file);
        return [];
    }

    /// <summary>
    /// Acciones de un archivo reciente de Windows (el .lnk de Recent): las del archivo de destino, como en los resultados. Si el
    /// destino no se resuelve o ya no existe, no hay panel (Enter igual abre el .lnk).
    /// </summary>
    private IReadOnlyList<ActionVm> RecentFileActions(RecentFile file)
    {
        string? target = _shell.ResolveLinkTarget(file.LnkPath);
        if (string.IsNullOrEmpty(target)) return [];
        bool isDir = System.IO.Directory.Exists(target);
        if (!isDir && !System.IO.File.Exists(target)) return [];
        var actions = _fileActions.Build(target, isDir, exploreShortcut: false); // en el Inicio Tab cambia de zona
        string id = FilesProvider.IdPrefix + target;
        return BuildActions(new SearchResult(id, System.IO.Path.GetFileName(target), null, IconRef.FromPath(target), FilesProvider.SectionName, 1.0, actions));
    }

    private AppEntry? CurrentHomeApp() => ActiveZone switch
    {
        HomeZone.Pinned when Pinned.Count > Sel => Pinned[Sel].App,
        HomeZone.Recents when Recents.Count > Sel => Recents[Sel].App, // null si es un archivo reciente (sin acciones)
        HomeZone.CategoryGrid when _categoryTiles.Count > Sel => _categoryTiles[Sel].App,
        _ => null,
    };

    // --- Anclados ----------------------------------------------------------------------------------------------

    public void TogglePin(string id)
    {
        if (PinPicker.Toggle(Settings.Pinned, id, MaxPinned).Blocked) return; // con el tope, anclar una más no hace nada
        _settings.Update(s => s with { Pinned = PinPicker.Toggle(s.Pinned, id, MaxPinned).Pinned });
        if (IsPinMode) SyncPinStates();
    }

    // --- Modo "Anclar apps" ------------------------------------------------------------------------------------

    /// <summary>Clic o Enter en el tile "Anclar": abre el selector (filtra con la caja de búsqueda, que se vacía).</summary>
    public void EnterPinMode()
    {
        if (IsPinMode) return;
        if (IsPanelOpen) ClosePanel();
        Text = "";
        SetZone(HomeZone.Search);
        IsPinMode = true;
        RebuildPinList(false);
        FocusSearchRequested?.Invoke();
    }

    /// <summary>Vuelve al Inicio con los anclados al día y el foco en la zona Anclados.</summary>
    public void ExitPinMode()
    {
        if (!IsPinMode) return;
        IsPinMode = false;
        Text = "";
        PinRows = [];
        SelectedPinRow = null;
        PinHasNoResults = false;
        RefreshHome();
        SetZone(Pinned.Count > 0 ? HomeZone.Pinned : HomeZone.Search, 0);
    }

    /// <summary>Esc/Backspace/breadcrumb: sale de la categoría o del modo Anclar.</summary>
    public void GoBack()
    {
        if (IsPinMode) ExitPinMode();
        else CloseCategory();
    }

    private void RebuildPinList(bool keepSelection)
    {
        string? keepId = keepSelection ? SelectedPinRow?.App.Id : null;
        var pinned = new HashSet<string>(Settings.Pinned, StringComparer.Ordinal);
        var groups = PinPicker.Group(_catalog.Apps, EffectiveCategory, Settings.CategoryOrder, Settings.HiddenCategories, Text);
        bool dark = _appearance.IsDark;
        var rows = new List<SelectableVm>(_catalog.Apps.Count + groups.Count);
        PinAppRowVm? sel = null, first = null;
        foreach (var g in groups)
        {
            rows.Add(new PinHeaderRowVm(g.Category, g.Apps.Count, dark));
            foreach (var app in g.Apps)
            {
                var row = new PinAppRowVm(app, pinned.Contains(app.Id));
                rows.Add(row);
                first ??= row;
                if (keepId is not null && app.Id == keepId) sel ??= row;
            }
        }
        sel ??= first;
        if (sel is not null) sel.IsSelected = true;
        PinRows = rows;
        SelectedPinRow = sel;
        PinHasNoResults = rows.Count == 0;
        PinCount = Settings.Pinned.Count;
    }

    /// <summary>Refleja en las filas el estado anclado/no anclado y el contador (tras alternar, o si cambian los settings).</summary>
    private void SyncPinStates()
    {
        var pinned = new HashSet<string>(Settings.Pinned, StringComparer.Ordinal);
        foreach (var r in PinRows)
            if (r is PinAppRowVm p) p.IsPinned = pinned.Contains(p.App.Id);
        PinCount = Settings.Pinned.Count;
    }

    public void SelectPinRow(PinAppRowVm row)
    {
        if (ReferenceEquals(SelectedPinRow, row)) return;
        if (SelectedPinRow is { } old) old.IsSelected = false;
        row.IsSelected = true;
        SelectedPinRow = row;
    }

    /// <summary>Clic en la fila o en su botón (o Enter): alterna anclar/desanclar al instante y se queda en el modo.</summary>
    public void TogglePinRow(PinAppRowVm row)
    {
        SelectPinRow(row);
        TogglePin(row.App.Id);
    }

    private bool MovePin(int delta)
    {
        var rows = PinRows;
        int cur = -1;
        for (int i = 0; i < rows.Count; i++) if (ReferenceEquals(rows[i], SelectedPinRow)) { cur = i; break; }
        for (int i = cur + delta; i >= 0 && i < rows.Count; i += delta)
            if (rows[i] is PinAppRowVm next) { SelectPinRow(next); break; }
        return true;
    }

    /// <summary>Clic derecho en una fila del modo Anclar: abre el panel de acciones de la app.</summary>
    public void ContextPin(PinAppRowVm row)
    {
        if (IsPanelOpen) ClosePanel();
        SelectPinRow(row);
        OpenPanel();
    }

    /// <summary>Botón de pin de un sugerido: lo ancla.</summary>
    public void PinSuggestion(TileVm tile)
    {
        if (tile is { IsSuggestion: true, App: { } app }) TogglePin(app.Id);
    }

    /// <summary>Drag-and-drop: mueve <paramref name="sourceId"/> a la posición de <paramref name="target"/>.</summary>
    public void MovePinned(string sourceId, TileVm target)
    {
        _settings.Update(s =>
        {
            var list = s.Pinned.ToList();
            int from = list.IndexOf(sourceId);
            if (from < 0) return s;
            // Se inserta en la posición original del destino: hacia atrás queda antes, hacia adelante queda después.
            int at = target.App is { } t ? list.IndexOf(t.Id) : list.Count - 1;
            if (at < 0) at = list.Count - 1;
            list.RemoveAt(from);
            list.Insert(Math.Min(at, list.Count), sourceId);
            return s with { Pinned = list };
        });
    }

    // --- Panel de acciones (Ctrl+K) y menú de energía ----------------------------------------------------------

    /// <summary>Clic derecho: selecciona el elemento y abre el panel de acciones como Ctrl+K.</summary>
    public void ContextRow(ItemRowVm row)
    {
        if (IsPanelOpen) ClosePanel();
        Select(row);
        OpenPanel();
    }

    public void ContextHome(SelectableVm item)
    {
        if (IsPanelOpen) ClosePanel();
        foreach (var z in new[] { HomeZone.Pinned, HomeZone.Recents, HomeZone.CategoryGrid })
        {
            var items = Items(z);
            for (int i = 0; i < items.Count; i++)
            {
                if (!ReferenceEquals(items[i], item)) continue;
                SetZone(z, i);
                OpenPanel();
                return;
            }
        }
    }

    public void TogglePanel()
    {
        if (IsPanelOpen) { ClosePanel(); return; }
        OpenPanel();
    }

    private void OpenPanel()
    {
        var actions = CurrentActions();
        if (actions.Count == 0) return;
        _panelAll = actions;
        PanelFilter = "";
        PanelMode = PanelMode.Actions;
        ApplyPanelFilter();
    }

    public void TogglePowerMenu()
    {
        if (PanelMode == PanelMode.Power) { ClosePanel(); return; }
        // Task.Run: Suspender/Hibernar bloquean hasta que el equipo se reanuda. Las destructivas piden confirmación.
        var items = new List<ActionVm>(6)
        {
            new(null, null, L.T("Bloquear", "Lock"), null, _ => Task.Run(_power.Lock)),
            new(null, null, L.T("Suspender", "Sleep"), null, _ => Task.Run(_power.Sleep)),
        };
        if (_power.CanHibernate) items.Add(new(null, null, L.T("Hibernar", "Hibernate"), null, _ => Task.Run(_power.Hibernate)));
        items.Add(new(null, null, L.T("Cerrar sesión", "Sign out"), null, _ => Task.Run(_power.SignOut), true));
        items.Add(new(null, null, L.T("Reiniciar", "Restart"), null, _ => Task.Run(_power.Restart), true));
        items.Add(new(null, null, L.T("Apagar", "Shut down"), null, _ => Task.Run(_power.Shutdown), true));
        _panelAll = items;
        PanelFilter = "";
        PanelMode = PanelMode.Power;
        ApplyPanelFilter();
    }

    public void ClosePanel()
    {
        CancelConfirm();
        _renameAction = null;
        RenameError = null;
        PanelMode = PanelMode.None;
        PanelItems = _panelAll = [];
    }

    partial void OnPanelFilterChanged(string value) => ApplyPanelFilter();

    private void ApplyPanelFilter()
    {
        string f = PanelFilter.Trim();
        var items = f.Length == 0
            ? _panelAll
            : _panelAll.Where(a => a.Title.Contains(f, StringComparison.CurrentCultureIgnoreCase)).ToList();
        foreach (var a in _panelAll) a.IsSelected = false;
        if (items.Count > 0) items[0].IsSelected = true;
        // Línea fina entre grupos: solo donde cambia el grupo en la lista que se ve (con el filtro, sin separadores sueltos).
        for (int i = 0; i < items.Count; i++) items[i].StartsGroup = i > 0 && items[i - 1].Group != items[i].Group;
        PanelItems = items;
        PanelSelectionChanged?.Invoke();
    }

    /// <summary>La selección del panel cambió con las flechas (la ventana la hace visible si el panel scrollea).</summary>
    public event Action? PanelSelectionChanged;

    public void MovePanel(int delta)
    {
        var items = PanelItems;
        int cur = -1;
        for (int i = 0; i < items.Count; i++) if (items[i].IsSelected) cur = i;
        int next = Math.Clamp(cur + delta, 0, items.Count - 1);
        if (items.Count == 0 || next == cur) return;
        CancelConfirm();
        if (cur >= 0) items[cur].IsSelected = false;
        items[next].IsSelected = true;
        PanelSelectionChanged?.Invoke();
    }

    public void SelectPanelItem(ActionVm a)
    {
        if (_confirming is not null && !SameAction(_confirming, a)) CancelConfirm();
        foreach (var x in PanelItems) x.IsSelected = ReferenceEquals(x, a);
    }

    public void RunPanelSelected()
    {
        foreach (var a in PanelItems)
            if (a.IsSelected) { RunPanelItem(a); return; }
    }

    /// <summary>Ejecuta una acción del panel; las destructivas piden una segunda pulsación sin cerrar el panel.</summary>
    public void RunPanelItem(ActionVm a)
    {
        if (a.Edit is not null) { BeginRename(a); return; } // el panel pasa al modo de edición, no se cierra
        if (NeedsConfirmation(a)) return;
        ClosePanel();
        RunConfirmed(a);
    }

    // --- Cambiar nombre (modo del panel) -------------------------------------------------------------------------

    private ActionVm? _renameAction;

    /// <summary>Texto seleccionado al entrar al modo (nombre sin extensión): la ventana lo aplica a la caja.</summary>
    public (int Start, int Length) RenameSelection { get; private set; }

    /// <summary>Entra al modo de edición del panel (si estaba cerrado, lo abre).</summary>
    private void BeginRename(ActionVm a)
    {
        if (a.Edit is not { } edit) return;
        CancelConfirm();
        _renameAction = a;
        RenameError = null;
        RenameSelection = (edit.SelectStart, edit.SelectLength);
        RenameText = edit.Text;
        PanelItems = [];
        PanelMode = PanelMode.Rename;
    }

    /// <summary>Esc en la caja: vuelve a la lista de acciones.</summary>
    public void CancelRename()
    {
        if (PanelMode != PanelMode.Rename) return;
        _renameAction = null;
        RenameError = null;
        PanelMode = PanelMode.Actions;
        // Las acciones del elemento siguen siendo las de la selección actual.
        _panelAll = CurrentActions();
        PanelFilter = "";
        ApplyPanelFilter();
    }

    private int _renaming;

    /// <summary>Enter en la caja: valida y renombra; si falla, el error queda debajo de la caja y no se cierra.</summary>
    public async Task CommitRenameAsync()
    {
        if (_renameAction?.Edit is not { } edit || Interlocked.Exchange(ref _renaming, 1) == 1) return;
        try
        {
            string? error = await edit.Commit(RenameText.Trim());
            if (PanelMode != PanelMode.Rename) return;
            if (error is not null) { RenameError = error; return; }
            var action = _renameAction;
            ClosePanel();
            if (action?.After == AfterAction.Refresh) RefreshAfterAction();
        }
        catch (Exception ex)
        {
            RenameError = L.T($"No se pudo cambiar el nombre ({ex.Message.TrimEnd('.', ' ')}).", $"Could not rename ({ex.Message.TrimEnd('.', ' ')}).");
        }
        finally { Interlocked.Exchange(ref _renaming, 0); }
    }

    partial void OnRenameTextChanged(string value)
    {
        if (RenameError is not null) RenameError = null; // al tipear, el error anterior ya no vale
    }

    // --- IActionHost: avisos y menú real de Windows ---------------------------------------------------------------

    private DispatcherTimer? _noticeTimer;

    /// <summary>Aviso corto en el footer por 2 s (un solo disparo, solo con la ventana visible).</summary>
    public void Notify(string message)
    {
        void Show()
        {
            if (!_shown) return;
            Notice = message;
            _noticeTimer ??= CreateNoticeTimer();
            _noticeTimer.Stop();
            _noticeTimer.Start();
        }
        if (_ui is null || SynchronizationContext.Current == _ui) Show();
        else _ui.Post(_ => Show(), null);
    }

    private DispatcherTimer CreateNoticeTimer()
    {
        var t = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(2) };
        t.Tick += (_, _) => { t.Stop(); Notice = null; };
        return t;
    }

    /// <summary>La ventana lo implementa: muestra el menú real en el hilo UI y devuelve si se eligió un comando.</summary>
    public Func<string, Task<bool>>? ShellMenuHandler { get; set; }

    public Task<bool> ShowShellMenuAsync(string path) => ShellMenuHandler?.Invoke(path) ?? Task.FromResult(false);

    /// <summary>El usuario tipeó con el foco en una grilla: el foco vuelve a la búsqueda.</summary>
    public void FocusSearchZone()
    {
        if (ActiveZone != HomeZone.Search) SetZone(HomeZone.Search);
    }

    // --- Esc / Backspace ---------------------------------------------------------------------------------------

    /// <summary>Esc: cierra panel, limpia texto, vuelve de la categoría; devuelve true si hay que ocultar la ventana.</summary>
    public bool Escape()
    {
        if (IsPanelOpen) { ClosePanel(); return false; }
        if (Text.Length > 0) { Text = ""; return false; }
        if (IsPinMode) { ExitPinMode(); return false; }
        if (IsCategoryView) { CloseCategory(); return false; }
        return true;
    }

    private static string ComputeInitials(string name)
    {
        var parts = name.Split([' ', '.', '_', '-'], StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return "?";
        if (parts.Length == 1) return parts[0][..Math.Min(2, parts[0].Length)].ToUpperInvariant();
        return (parts[0][..1] + parts[^1][..1]).ToUpperInvariant();
    }
}
