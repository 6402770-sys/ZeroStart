using FluentAssertions;
using ZeroStart.Core.Apps;
using ZeroStart.Core.Search;
using ZeroStart.Core.Settings;

namespace ZeroStart.Core.Tests.Apps;

public class AppsProviderTests : IDisposable
{
    private sealed class Catalog(params AppEntry[] apps) : IAppCatalog
    {
        public IReadOnlyList<AppEntry> Apps { get; } = apps;
        public event Action? Changed { add { } remove { } }
    }

    private sealed class Launcher : IAppLauncher
    {
        public List<string> Calls { get; } = [];
        public Task LaunchAsync(AppEntry app, bool runAsAdmin = false) { Calls.Add((runAsAdmin ? "admin:" : "open:") + app.Name); return Task.CompletedTask; }
        public Task OpenLocationAsync(AppEntry app) { Calls.Add("loc:" + app.Name); return Task.CompletedTask; }
        public Task UninstallAsync(AppEntry app) { Calls.Add("uninstall:" + app.Name); return Task.CompletedTask; }
    }

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "zs-apps-" + Guid.NewGuid().ToString("N"));

    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    private static AppEntry App(string name, string category = "Otros", string? target = null, bool packaged = false) =>
        new("app:" + name, name, category, IconRef.FromAumid(name), PreparedText.Create(name), target, packaged);

    private static async Task<IReadOnlyList<SearchResult>> Q(AppsProvider p, string text) =>
        await p.QueryAsync(new Query(text, text.Trim()), CancellationToken.None);

    [Fact]
    public async Task Contract_values()
    {
        var p = new AppsProvider(new Catalog(), new Launcher());
        p.Id.Should().Be("apps");
        p.Prefixes.Should().BeEmpty();
        p.ParticipatesInGlobalSearch.Should().BeTrue();
        p.Weight.Should().Be(1.0);
        p.MaxResults.Should().Be(8);
        p.IsFallback.Should().BeFalse();
        (await Q(p, "")).Should().BeEmpty();
    }

    [Fact]
    public async Task Finds_by_prefix_and_shows_category_as_subtitle()
    {
        var p = new AppsProvider(new Catalog(App("Visual Studio Code", "Desarrollo"), App("Steam", "Juegos")), new Launcher());
        var r = await Q(p, "visu");
        r.Should().ContainSingle();
        r[0].Title.Should().Be("Visual Studio Code");
        r[0].Subtitle.Should().Be("Desarrollo");
        r[0].Section.Should().Be("Apps");
        r[0].Id.Should().Be("app:Visual Studio Code");
    }

    [Fact]
    public async Task Weak_matches_below_threshold_are_dropped()
    {
        // "vs" matcheaba "Explorador de archivos" (subsecuencia dispersa).
        var p = new AppsProvider(new Catalog(App("Explorador de archivos", "Sistema")), new Launcher());
        (await Q(p, "vs")).Should().BeEmpty();
    }

    [Fact]
    public async Task Strong_match_drops_far_weaker_results()
    {
        var apps = new[] { App("Copias de seguridad de Windows"), App("Visual Studio Code"), App("Configuración del sistema") };
        var r = await Q(new AppsProvider(new Catalog(apps), new Launcher()), "code");
        r.Select(x => x.Title).Should().Equal("Visual Studio Code");
    }

    [Fact]
    public async Task Caps_at_eight_sorted_by_score()
    {
        var apps = Enumerable.Range(0, 20).Select(i => App("Calc " + i)).Append(App("Calc")).ToArray();
        var r = await Q(new AppsProvider(new Catalog(apps), new Launcher()), "calc");
        r.Should().HaveCount(8);
        r[0].Title.Should().Be("Calc");
        r.Select(x => x.Score).Should().BeInDescendingOrder();
    }

    [Fact]
    public async Task User_category_override_is_shown()
    {
        Directory.CreateDirectory(_dir);
        var store = new SettingsStore(Path.Combine(_dir, "s.json"));
        store.Update(s => s with { CategoryOverrides = new Dictionary<string, string> { ["app:Steam"] = "Mis cosas" } });
        var p = new AppsProvider(new Catalog(App("Steam", "Juegos")), new Launcher(), store);
        (await Q(p, "steam"))[0].Subtitle.Should().Be("Mis cosas");
    }

    [Fact]
    public async Task Win32_app_has_admin_location_and_uninstall_actions()
    {
        var l = new Launcher();
        var p = new AppsProvider(new Catalog(App("7-Zip", target: @"C:\Program Files\7-Zip\7zFM.exe")), l);
        var a = (await Q(p, "7-zip"))[0].Actions;
        a.Select(x => x.Title).Should().Equal("Abrir", "Ejecutar como administrador", "Abrir ubicación del archivo", "Desinstalar");
        a[0].Shortcut.Should().BeNull();
        a[1].Shortcut.Should().Be(new Shortcut(true, true, false, "Enter"));
        a[2].Shortcut.Should().Be(new Shortcut(true, false, false, "O"));
        a.Where(x => x.Destructive).Select(x => x.Title).Should().Equal("Desinstalar");

        foreach (var x in a) await x.Execute(new ActionContext());
        l.Calls.Should().Equal("open:7-Zip", "admin:7-Zip", "loc:7-Zip", "uninstall:7-Zip");
    }

    [Fact]
    public async Task Packaged_app_hides_admin_and_location()
    {
        var p = new AppsProvider(new Catalog(App("Calculadora", target: null, packaged: true)), new Launcher());
        (await Q(p, "calculadora"))[0].Actions.Select(x => x.Title).Should().Equal("Abrir", "Desinstalar");
    }

    [Fact]
    public void Pin_is_not_provided_here_the_view_model_adds_it()
    {
        var acts = AppsProvider.BuildActions(App("X", target: @"C:\x.exe"), new Launcher());
        acts.Select(x => x.Title).Should().NotContain(["Anclar", "Desanclar"]);
    }
}
