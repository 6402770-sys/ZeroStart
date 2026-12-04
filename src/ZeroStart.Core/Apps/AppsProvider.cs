using ZeroStart.Core.Localization;
using ZeroStart.Core.Clipboard;
using ZeroStart.Core.Search;
using ZeroStart.Core.Settings;
using ZeroStart.Core.Shell;
using ZeroStart.Core.Shortcuts;

namespace ZeroStart.Core.Apps;

/// <summary>
/// Apps instaladas: fuzzy sobre el nombre preparado del catálogo. Sin prefijo, global, máx. 8.
/// El subtítulo es la categoría efectiva (con overrides del usuario).
/// Anclar/Desanclar NO está acá: lo agrega el ViewModel (única fuente), porque también aplica a las apps de la
/// vista Inicio, que no pasan por el provider.
/// </summary>
public sealed class AppsProvider : ISearchProvider
{
    public const string SectionName = "Apps";

    /// <summary>Debajo de este score el resultado se descarta ("vs" ya no matchea "Explorador de archivos").</summary>
    public const float MinScore = 0.45f;
    private const float StrongScore = 0.85f, StrongCutoff = 0.2f;

    private static readonly IReadOnlyList<string> NoPrefixes = [];

    private readonly IAppCatalog _catalog;
    private readonly IAppLauncher _launcher;
    private readonly SettingsStore? _settings;
    private readonly ISettingsLauncher? _settingsLauncher;
    private readonly ShortcutMap _map;
    private readonly IShellItemActions? _shell;
    private readonly IClipboardWriter? _clipboard;

    public AppsProvider(IAppCatalog catalog, IAppLauncher launcher, SettingsStore? settings = null,
        ISettingsLauncher? settingsLauncher = null, ShortcutMap? map = null,
        IShellItemActions? shell = null, IClipboardWriter? clipboard = null)
    {
        _shell = shell;
        _clipboard = clipboard;
        _settingsLauncher = settingsLauncher;
        _map = map ?? ShortcutMap.Default;
        _catalog = catalog;
        _launcher = launcher;
        _settings = settings;
    }

    public string Id => "apps";
    public IReadOnlyList<string> Prefixes => NoPrefixes;
    public bool ParticipatesInGlobalSearch => true;
    public double Weight => 1.0;
    public int MaxResults => 8;
    public bool IsFallback => false;

    public ValueTask<IReadOnlyList<SearchResult>> QueryAsync(Query q, CancellationToken ct)
    {
        string nq = FuzzyMatcher.NormalizeQuery(q.Text);
        if (nq.Length == 0) return new([]);

        var apps = _catalog.Apps;
        var hits = new List<(AppEntry App, float Score)>(16);
        for (int i = 0; i < apps.Count; i++)
        {
            var app = apps[i];
            float s = FuzzyMatcher.Score(nq, app.Prepared);
            if (s >= MinScore) hits.Add((app, s));
        }
        if (hits.Count == 0) return new([]);

        hits.Sort(static (a, b) => b.Score.CompareTo(a.Score));
        int take = Math.Min(hits.Count, MaxResults);
        // Con un match fuerte, el ruido muy por debajo no aporta: se corta a (mejor − 0,2).
        float best = hits[0].Score;
        if (best >= StrongScore)
            while (take > 1 && hits[take - 1].Score < best - StrongCutoff) take--;
        var overrides = _settings?.Current.CategoryOverrides;
        var list = new List<SearchResult>(take);
        for (int i = 0; i < take; i++)
        {
            var (app, score) = hits[i];
            string category = overrides is not null && overrides.TryGetValue(app.Id, out var c) && !string.IsNullOrWhiteSpace(c)
                ? c : app.Category;
            list.Add(new SearchResult(app.Id, app.Name, Categories.DisplayName(category), app.Icon, SectionName, score, BuildActions(app, _launcher, _settingsLauncher, _map, _shell, _clipboard)));
        }
        return new(list);
    }

    /// <summary>
    /// Acciones de una app, en grupos como el menú contextual de Windows: Abrir (Enter), Ejecutar como administrador
    /// (Ctrl+Shift+Enter) y Abrir ubicación del archivo (Ctrl+O) solo Win32 con exe conocido | Mover a categoría… (Ctrl+M)
    /// (la VM suma Anclar/Desanclar acá) | Copiar como ruta de acceso, Crear acceso directo (Win32 con <paramref name="shell"/>) y
    /// Desinstalar (abre Configuración) | Propiedades y Mostrar más opciones (Win32 con <paramref name="shell"/>, sobre el .lnk).
    /// Las usa también la vista Inicio. Las apps de la Store (MSIX) solo tienen las de siempre.
    /// </summary>
    public static IReadOnlyList<ResultAction> BuildActions(AppEntry app, IAppLauncher launcher,
        ISettingsLauncher? settingsLauncher = null, ShortcutMap? map = null,
        IShellItemActions? shell = null, IClipboardWriter? clipboard = null)
    {
        map ??= ShortcutMap.Default;
        var actions = new List<ResultAction>(8)
        {
            new(L.T("Abrir", "Open"), null, _ => launcher.LaunchAsync(app)),
        };
        if (app.HasTargetFile)
        {
            actions.Add(new(L.T("Ejecutar como administrador", "Run as administrator"), map.For(ShortcutIds.AppRunAsAdmin),
                _ => launcher.LaunchAsync(app, runAsAdmin: true)));
            actions.Add(new(L.T("Abrir ubicación del archivo", "Open file location"), map.For(ShortcutIds.AppOpenLocation),
                _ => launcher.OpenLocationAsync(app)));
        }
        if (settingsLauncher is not null)
            actions.Add(new(L.T("Mover a categoría…", "Move to category…"), map.For(ShortcutIds.AppMoveCategory),
                _ => { settingsLauncher.Open(SettingsPage.Apps, app.Id); return Task.CompletedTask; }, Group: 1));

        bool shellItems = shell is not null && !app.IsPackaged;
        if (shellItems)
        {
            // Ruta de acceso: el exe de destino; si no se conoce, la del .lnk del Menú Inicio (se busca al ejecutar).
            actions.Add(new(L.T("Copiar como ruta de acceso", "Copy as path"), map.Optional(ShortcutIds.CopyExtra), async _ =>
            {
                string? path = app.HasTargetFile ? app.TargetPath : await Task.Run(() => shell!.FindStartMenuLink(app.Name));
                if (path is not null && clipboard is not null) await clipboard.SetTextAsync(path);
            }, Group: 2));
            actions.Add(new(L.T("Crear acceso directo", "Create shortcut"), map.Optional(ShortcutIds.FileCreateShortcut), async ctx =>
            {
                string? target = app.HasTargetFile ? app.TargetPath : await Task.Run(() => shell!.FindStartMenuLink(app.Name));
                if (target is null) { ctx.Host?.Notify(L.T("No se encontró el programa para crear el acceso directo.", "Could not find the program to create the shortcut.")); return; }
                try
                {
                    await shell!.CreateDesktopShortcutAsync(target, app.Name).ConfigureAwait(false);
                    ctx.Host?.Notify(L.T("Acceso directo creado en el Escritorio.", "Shortcut created on the Desktop."));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    ctx.Host?.Notify(L.T($"No se pudo crear el acceso directo ({ex.Message.TrimEnd('.', ' ')}).", $"Could not create the shortcut ({ex.Message.TrimEnd('.', ' ')})."));
                }
            }, Group: 2, After: AfterAction.Stay));
        }
        // Destructive: en MSIX queda segunda (Ctrl+Enter), así pide confirmación en vez de ejecutarse directo.
        actions.Add(new(L.T("Desinstalar", "Uninstall"), null, _ => launcher.UninstallAsync(app), Destructive: true, Group: 2));
        if (shellItems)
        {
            // Propiedades y menú real sobre el .lnk del Menú Inicio (si no hay, sobre el exe de destino).
            Task<string?> Link() => Task.Run(() => shell!.FindStartMenuLink(app.Name) ?? (app.HasTargetFile ? app.TargetPath : null));
            actions.Add(new(L.T("Propiedades", "Properties"), map.Optional(ShortcutIds.FileProperties), async _ =>
            {
                if (await Link() is { } p) await shell!.ShowPropertiesAsync(p);
            }, Group: 3));
            actions.Add(new(L.T("Mostrar más opciones", "Show more options"), map.Optional(ShortcutIds.FileMoreOptions), async ctx =>
            {
                if (ctx.Host is { } host && await Link() is { } p) await host.ShowShellMenuAsync(p);
            }, Group: 3, After: AfterAction.Stay));
        }
        return actions;
    }
}
