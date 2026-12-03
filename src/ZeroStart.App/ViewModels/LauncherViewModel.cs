using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using ZeroStart.Core.Apps;
using ZeroStart.Core.Clipboard;
using ZeroStart.Core.Commands;
using ZeroStart.Core.Search;
using ZeroStart.Core.Settings;
using ZeroStart.Core.Shortcuts;
using ZeroStart.Core.Snippets;
using ZeroStart.Platform.Identity;

namespace ZeroStart.App.ViewModels;

public enum HomeZone { Search, Pinned, Recents, Categories, CategoryGrid }

public enum PanelMode { None, Actions, Power }

public sealed partial class LauncherViewModel : ObservableObject
{
    private const int GridColumns = 6;
    private const int MaxPinned = 12;
    private const int MaxRecents = 6;
    private const int DebounceMs = 30;

    private readonly BackendLoader _backend;
    private readonly IAppCatalog _catalog;
    private readonly SettingsStore _settings;
    private readonly IPowerCommands _power;
    private readonly IAppLauncher _launcher;
    private readonly ISettingsLauncher _settingsLauncher;
    private readonly ShortcutMap _map;
    private readonly SynchronizationContext? _ui = SynchronizationContext.Current;
    private CancellationTokenSource? _searchCts;
    private bool _shown;
    private readonly int[] _zoneSel = new int[5];
    private List<TileVm> _categoryTiles = [];
    private IReadOnlyList<ActionVm> _panelAll = [];

    public LauncherViewModel(BackendLoader backend, IAppCatalog catalog, SettingsStore settings,
        IPowerCommands power, IAppLauncher launcher, ISettingsLauncher settingsLauncher, ShortcutMap map)
    {
        _settingsLauncher = settingsLauncher;
        _map = map;
        _map.Changed += () => _ui?.Post(_ => { OnPropertyChanged(nameof(HintsText)); OnPropertyChanged(nameof(ActionsChip)); PrefixChip = _map.ChipFor(Text); }, null);
        _backend = backend;
        _catalog = catalog;
        _settings = settings;
        _power = power;
        _launcher = launcher;
        UserName = UserInfo.GetDisplayName();
        Initials = ComputeInitials(UserName);
        LoadAvatar();
        _settings.Changed += _ => _ui?.Post(_ => { if (_shown) RefreshHome(); }, null);
        _catalog.Changed += () => _ui?.Post(_ => { if (_shown) RefreshHome(); }, null);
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

    [ObservableProperty] private PanelMode _panelMode;
    [ObservableProperty] private string _panelFilter = "";
    [ObservableProperty] private IReadOnlyList<ActionVm> _panelItems = [];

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
    public bool IsPanelOpen => PanelMode != PanelMode.None;
    public bool PanelShowFilter => PanelMode == PanelMode.Actions;
    public string PanelTitle => PanelMode == PanelMode.Power ? "Energía" : "Acciones";
    /// <summary>Chip del atajo del panel de acciones (el efectivo, p. ej. "Ctrl K").</summary>
    public string ActionsChip => ActionVm.FormatShortcut(_map.For(ShortcutIds.LauncherActions)) ?? "";
    public string HintsText => IsResultsMode
        ? $"↑↓ Mover  ·  ↵ Abrir  ·  {ActionsChip} Acciones  ·  Esc Limpiar"
        : $"↵ Abrir  ·  {ActionsChip} Acciones";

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

    partial void OnOpenCategoryChanged(string? value) => OnPropertyChanged(nameof(IsCategoryView));

    partial void OnPanelModeChanged(PanelMode value)
    {
        OnPropertyChanged(nameof(IsPanelOpen));
        OnPropertyChanged(nameof(PanelShowFilter));
        OnPropertyChanged(nameof(PanelTitle));
    }

    partial void OnIsResultsModeChanged(bool value) => OnPropertyChanged(nameof(HintsText));

    // --- Mostrar / ocultar -------------------------------------------------------------------------------------

    public void OnShown()
    {
        _shown = true;
        RefreshHome();
    }

    /// <summary>Libera todo lo transitorio: texto, resultados, categoría abierta y paneles.</summary>
    public void OnHidden()
    {
        _shown = false;
        CancelConfirm();
        _searchCts?.Cancel();
        PanelMode = PanelMode.None;
        PanelFilter = "";
        PanelItems = _panelAll = [];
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
        PrefixChip = _map.ChipFor(value);
        IsResultsMode = value.Length > 0;
        _searchCts?.Cancel();
        if (value.Length == 0)
        {
            ResultRows = [];
            SelectedItem = null;
            HasNoResults = false;
            return;
        }
        if (ActiveZone != HomeZone.Search) SetZone(HomeZone.Search);
        var cts = _searchCts = new CancellationTokenSource();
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

    private List<ActionVm> BuildActions(SearchResult r)
    {
        var list = new List<ActionVm>(r.Actions.Count + 1);
        for (int i = 0; i < r.Actions.Count; i++)
        {
            var a = r.Actions[i];
            string? chip = i == 0 ? "↵" : ActionVm.FormatShortcut(a.Shortcut) ?? (i == 1 ? ActionVm.FormatShortcut(_map.For(ShortcutIds.LauncherSecondary)) : null);
            list.Add(new ActionVm(r.Id, r.Section, a.Title, chip, a.Execute, a.Destructive, false, a.Shortcut));
        }
        if (r.Id.StartsWith("app:", StringComparison.Ordinal))
        {
            var pinned = _settings.Current.Pinned;
            bool isPinned = pinned.Contains(r.Id);
            if (isPinned || pinned.Count < MaxPinned)
                // Única fuente de Anclar/Desanclar (el provider de apps no lo agrega: también aplica a la vista Inicio).
                list.Add(new ActionVm(null, null, isPinned ? "Desanclar" : "Anclar", ActionVm.FormatShortcut(_map.For(ShortcutIds.ItemPin)),
                    _ => { TogglePin(r.Id); return Task.CompletedTask; }, false, true, _map.For(ShortcutIds.ItemPin)));
        }
        return list;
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
        if (pinned.Count < MaxPinned) pinned.Add(new TileVm(null));
        Pinned = pinned;

        var recents = new List<RecentVm>(MaxRecents);
        if (_backend.Ready.IsCompletedSuccessfully)
        {
            var now = DateTimeOffset.UtcNow;
            foreach (var (id, at) in _backend.Ready.Result.Frecency.Recent(MaxRecents * 5))
            {
                if (recents.Count >= MaxRecents) break;
                if (byId.TryGetValue(id, out var app)) recents.Add(new RecentVm(app, RelativeTime.Format(at, now)));
            }
        }
        Recents = recents;

        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var a in apps)
        {
            string c = EffectiveCategory(a);
            counts[c] = counts.GetValueOrDefault(c) + 1;
        }
        var hidden = new HashSet<string>(Settings.HiddenCategories, StringComparer.OrdinalIgnoreCase);
        var ordered = CategoryOrdering.Effective(Settings.CategoryOrder, counts.Keys);
        var cats = new List<CategoryVm>();
        foreach (var n in ordered)
            if (!hidden.Contains(n) && counts.TryGetValue(n, out int cnt) && cnt > 0) cats.Add(new CategoryVm(n, cnt));
        Categories = cats;

        if (OpenCategory is { } open) BuildCategoryGrid(open);

        // Conserva la zona activa y su selección si aún es válida.
        if (zone == HomeZone.CategoryGrid && OpenCategory is null) zone = HomeZone.Categories;
        SetZone(CountOf(zone) > 0 ? zone : HomeZone.Search);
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
        if (IsResultsMode || IsCategoryView) return;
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
                int i = Sel + delta;
                if (i >= 0 && i < Items(ActiveZone).Count) SetZone(ActiveZone, i);
                else if (i < 0)
                {
                    int last = Pinned.Count == 0 ? 0 : ((Pinned.Count - 1) / GridColumns) * GridColumns;
                    SetZone(Pinned.Count > 0 ? HomeZone.Pinned : HomeZone.Search, last);
                }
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
                SetZone(HomeZone.Categories, Math.Min(Sel, Categories.Count - 1));
                return true;
            case HomeZone.Categories when delta < 0 && Recents.Count > 0:
                SetZone(HomeZone.Recents, Math.Min(Sel, Recents.Count - 1));
                return true;
            case HomeZone.Recents:
            case HomeZone.Categories:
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
        AppsProvider.BuildActions(app, _launcher, _settingsLauncher, _map));

    /// <summary>Enter (secondary=false) o Ctrl+Enter (secondary=true).</summary>
    public void ActivateSelected(bool secondary)
    {
        if (IsResultsMode)
        {
            if (SelectedItem is not { } item) return;
            int idx = secondary ? 1 : 0;
            int real = item.Result.Actions.Count;
            if (idx < real) RunAction(item.Actions[idx]);
            return;
        }
        if (secondary) return;
        switch (ActiveZone)
        {
            case HomeZone.Pinned when Pinned[Sel] is { } t: ActivateTile(t); break;
            case HomeZone.CategoryGrid when _categoryTiles.Count > 0: ActivateTile(_categoryTiles[Sel]); break;
            case HomeZone.Recents when Recents.Count > 0: LaunchApp(Recents[Sel].App); break;
            case HomeZone.Categories when Categories.Count > 0: OpenCategoryByName(Categories[Sel].Name); break;
        }
    }

    public event Action? FocusSearchRequested;

    public void ActivateTile(TileVm tile)
    {
        if (tile.App is { } app) LaunchApp(app);
        else FocusSearchRequested?.Invoke();
    }

    public void ActivateRecent(RecentVm r) => LaunchApp(r.App);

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
        if (a.ResultId is { } id && a.Section != SearchSections.Calculator && a.Section != ClipboardProvider.SectionName
            && a.Section != SnippetsProvider.SectionName)
        {
            if (_backend.Ready.IsCompletedSuccessfully) _backend.Ready.Result.Frecency.Record(id);
            else _ = _backend.Ready.ContinueWith(t => { if (t.IsCompletedSuccessfully) t.Result.Frecency.Record(id); });
        }
        HideRequested?.Invoke();
        _ = ExecuteSafe(a);
    }

    private static async Task ExecuteSafe(ActionVm a)
    {
        try { await a.Execute(new ActionContext()); }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"Acción '{a.Title}': {ex}"); }
    }

    /// <summary>Atajos de las acciones del elemento seleccionado (Ctrl+Shift+Enter, Ctrl+O...).</summary>
    public bool TryRunShortcut(Key key, ModifierKeys mods)
    {
        if (mods == ModifierKeys.None && key != Key.Enter) return false;
        var actions = CurrentActions();
        foreach (var a in actions)
        {
            if (a.Key is { } k && k == key && a.Mods == mods) { RunAction(a); return true; }
        }
        return false;
    }

    private IReadOnlyList<ActionVm> CurrentActions()
    {
        if (IsResultsMode) return SelectedItem?.Actions ?? [];
        return CurrentHomeApp() is { } app ? BuildActions(MakeAppResult(app)) : [];
    }

    private AppEntry? CurrentHomeApp() => ActiveZone switch
    {
        HomeZone.Pinned when Pinned.Count > Sel => Pinned[Sel].App,
        HomeZone.Recents when Recents.Count > Sel => Recents[Sel].App,
        HomeZone.CategoryGrid when _categoryTiles.Count > Sel => _categoryTiles[Sel].App,
        _ => null,
    };

    // --- Anclados ----------------------------------------------------------------------------------------------

    public void TogglePin(string id)
    {
        _settings.Update(s =>
        {
            var list = s.Pinned.ToList();
            if (!list.Remove(id) && list.Count < MaxPinned) list.Add(id);
            return s with { Pinned = list };
        });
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
            new(null, null, "Bloquear", null, _ => Task.Run(_power.Lock)),
            new(null, null, "Suspender", null, _ => Task.Run(_power.Sleep)),
        };
        if (_power.CanHibernate) items.Add(new(null, null, "Hibernar", null, _ => Task.Run(_power.Hibernate)));
        items.Add(new(null, null, "Cerrar sesión", null, _ => Task.Run(_power.SignOut), true));
        items.Add(new(null, null, "Reiniciar", null, _ => Task.Run(_power.Restart), true));
        items.Add(new(null, null, "Apagar", null, _ => Task.Run(_power.Shutdown), true));
        _panelAll = items;
        PanelFilter = "";
        PanelMode = PanelMode.Power;
        ApplyPanelFilter();
    }

    public void ClosePanel()
    {
        CancelConfirm();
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
        PanelItems = items;
    }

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
        if (NeedsConfirmation(a)) return;
        ClosePanel();
        RunConfirmed(a);
    }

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
