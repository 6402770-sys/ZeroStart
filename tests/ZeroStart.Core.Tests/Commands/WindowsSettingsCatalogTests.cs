using System.Diagnostics;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using ZeroStart.Core.Apps;
using ZeroStart.Core.Commands;
using ZeroStart.Core.Search;
using ZeroStart.Core.Storage;

namespace ZeroStart.Core.Tests.Commands;

public sealed class WindowsSettingsCatalogTests : IAsyncLifetime
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "zs-wsc-" + Guid.NewGuid().ToString("N"));
    private FrecencyStore _frecency = null!;

    public Task InitializeAsync()
    {
        _frecency = new FrecencyStore(new Database(Path.Combine(_dir, "t.db")));
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        await _frecency.DisposeAsync();
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(_dir, true); } catch { }
    }

    private sealed class NoPower : IPowerCommands
    {
        public bool CanHibernate => true;
        public void Lock() { }
        public void Sleep() { }
        public void Hibernate() { }
        public void SignOut() { }
        public void Restart() { }
        public void Shutdown() { }
        public void EmptyRecycleBin() { }
    }

    private sealed class Catalog(params AppEntry[] apps) : IAppCatalog
    {
        public IReadOnlyList<AppEntry> Apps { get; } = apps;
        public event Action? Changed { add { } remove { } }
    }

    private sealed class Launcher : IAppLauncher
    {
        public Task LaunchAsync(AppEntry app, bool runAsAdmin = false) => Task.CompletedTask;
        public Task OpenLocationAsync(AppEntry app) => Task.CompletedTask;
        public Task UninstallAsync(AppEntry app) => Task.CompletedTask;
    }

    private static AppEntry App(string name, string category = "Otros") =>
        new("app:" + name, name, category, IconRef.FromAumid(name), PreparedText.Create(name));

    private SearchEngine Engine() => new(
    [
        new AppsProvider(new Catalog(App("Visual Studio Code", "Desarrollo"), App("Steam", "Juegos"), App("Google Chrome"),
            App("Calculadora"), App("Bloc de notas"), App("Configuración de Xbox"), App("Windows Terminal")), new Launcher()),
        new SystemCommandsProvider(new NoPower(), _ => { }, () => true),
    ], _frecency);

    [Fact]
    public void Catalog_is_large_enough_and_ids_are_unique()
    {
        WindowsSettingsCatalog.All.Count.Should().BeInRange(60, 120);
        WindowsSettingsCatalog.All.Select(s => s.Id).Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void Every_entry_is_well_formed()
    {
        foreach (var s in WindowsSettingsCatalog.All)
        {
            s.Uri.Should().StartWith("ms-settings:", s.Id);
            s.Uri.Should().MatchRegex("^ms-settings:[a-z0-9-]*$", s.Id);
            s.Aliases.Should().NotBeEmpty(s.Id);
            s.Title.Should().NotBeNullOrWhiteSpace(s.Id);
            s.Glyph.Should().HaveLength(1, s.Id);
            s.Subtitle.Should().StartWith("Configuración", s.Id);
        }
    }

    [Fact]
    public void Existing_ids_are_kept()
    {
        var ids = WindowsSettingsCatalog.All.Select(s => s.Id).ToList();
        ids.Should().Contain(["settings", "wifi", "bluetooth", "display", "sound", "personalization", "apps", "startupapps", "update",
            "power", "storage", "privacy", "mouse", "keyboard", "datetime", "language", "notifications", "darkmode", "project"]);
    }

    [Fact]
    public void Accessibility_entries_have_the_windows_path_as_subtitle()
    {
        WindowsSettingsCatalog.All.Single(s => s.Id == "accessibility").Subtitle.Should().Be("Configuración › Accesibilidad");
        WindowsSettingsCatalog.All.Single(s => s.Id == "visualeffects").Subtitle.Should().Be("Configuración › Accesibilidad › Efectos visuales");
        WindowsSettingsCatalog.All.Single(s => s.Id == "visualeffects").Uri.Should().Be("ms-settings:easeofaccess-visualeffects");
        WindowsSettingsCatalog.All.Single(s => s.Id == "accessibility").Uri.Should().Be("ms-settings:easeofaccess");
    }

    [Theory]
    [InlineData("accesibilidad", "Accesibilidad", 1)]
    [InlineData("efectos visuales", "Efectos visuales", 3)]
    [InlineData("luz nocturna", "Luz nocturna", 3)]
    [InlineData("vpn", "VPN", 3)]
    [InlineData("bluetooth", "Bluetooth y dispositivos", 3)]
    [InlineData("impresora", "Impresoras y escáneres", 3)]
    [InlineData("tema", "Temas", 3)]
    public async Task Global_search_ranks_the_right_page(string text, string title, int topN)
    {
        var res = await Engine().SearchAsync(text, default);
        res.Items.Take(topN).Select(r => r.Title).Should().Contain(title);
        if (topN == 1) res.Items[0].Title.Should().Be(title);
    }

    [Theory]
    [InlineData("code", "Visual Studio Code")]
    [InlineData("steam", "Steam")]
    [InlineData("chrome", "Google Chrome")]
    public async Task Settings_do_not_cover_apps_in_global_search(string text, string app)
    {
        var res = await Engine().SearchAsync(text, default);
        res.Items[0].Title.Should().Be(app);
    }

    [Fact]
    public async Task Opening_a_page_starts_its_uri()
    {
        var started = new List<ProcessStartInfo>();
        var p = new SystemCommandsProvider(new NoPower(), psi => started.Add(psi), () => true);
        var r = await p.QueryAsync(new Query("efectos visuales", "efectos visuales"), CancellationToken.None);
        await r[0].Actions[0].Execute(new ActionContext());
        started.Single().FileName.Should().Be("ms-settings:easeofaccess-visualeffects");
    }
}
