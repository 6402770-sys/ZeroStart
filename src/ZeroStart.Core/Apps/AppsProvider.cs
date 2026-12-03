using ZeroStart.Core.Search;
using ZeroStart.Core.Settings;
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

    public AppsProvider(IAppCatalog catalog, IAppLauncher launcher, SettingsStore? settings = null,
        ISettingsLauncher? settingsLauncher = null, ShortcutMap? map = null)
    {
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
            list.Add(new SearchResult(app.Id, app.Name, category, app.Icon, SectionName, score, BuildActions(app, _launcher, _settingsLauncher, _map)));
        }
        return new(list);
    }

    /// <summary>
    /// Acciones de una app: Abrir (Enter), Ejecutar como administrador (Ctrl+Shift+Enter) y Abrir ubicación (Ctrl+O)
    /// solo Win32 con exe conocido, Desinstalar (abre Configuración). Las usa también la vista Inicio.
    /// Con <paramref name="settingsLauncher"/> suma "Mover a categoría…" (Ctrl+M): abre la configuración con la app seleccionada.
    /// </summary>
    public static IReadOnlyList<ResultAction> BuildActions(AppEntry app, IAppLauncher launcher,
        ISettingsLauncher? settingsLauncher = null, ShortcutMap? map = null)
    {
        map ??= ShortcutMap.Default;
        var actions = new List<ResultAction>(4)
        {
            new("Abrir", null, _ => launcher.LaunchAsync(app)),
        };
        if (app.HasTargetFile)
        {
            actions.Add(new("Ejecutar como administrador", map.For(ShortcutIds.AppRunAsAdmin),
                _ => launcher.LaunchAsync(app, runAsAdmin: true)));
            actions.Add(new("Abrir ubicación del archivo", map.For(ShortcutIds.AppOpenLocation),
                _ => launcher.OpenLocationAsync(app)));
        }
        if (settingsLauncher is not null)
            actions.Add(new("Mover a categoría…", map.For(ShortcutIds.AppMoveCategory),
                _ => { settingsLauncher.Open(SettingsPage.Apps, app.Id); return Task.CompletedTask; }));
        // Destructive: en MSIX queda segunda (Ctrl+Enter), así pide confirmación en vez de ejecutarse directo.
        actions.Add(new("Desinstalar", null, _ => launcher.UninstallAsync(app), Destructive: true));
        return actions;
    }
}
