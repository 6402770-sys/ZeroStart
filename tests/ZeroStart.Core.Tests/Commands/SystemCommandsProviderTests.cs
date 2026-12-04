using System.Diagnostics;
using FluentAssertions;
using ZeroStart.Core.Commands;
using ZeroStart.Core.Search;

namespace ZeroStart.Core.Tests.Commands;

public sealed class SystemCommandsProviderTests
{
    private sealed class FakePower : IPowerCommands
    {
        public bool CanHibernate { get; set; } = true;
        public List<string> Calls { get; } = [];
        public void Lock() => Calls.Add("lock");
        public void Sleep() => Calls.Add("sleep");
        public void Hibernate() => Calls.Add("hibernate");
        public void SignOut() => Calls.Add("signout");
        public void Restart() => Calls.Add("restart");
        public void Shutdown() => Calls.Add("shutdown");
        public void EmptyRecycleBin() => Calls.Add("bin");
    }

    private readonly FakePower _power = new();
    private readonly List<ProcessStartInfo> _started = [];
    private bool _wt;

    private SystemCommandsProvider Provider() => new(_power, psi => _started.Add(psi), () => _wt);
    private static Query Global(string t) => new(t, t);
    private static Query Prefixed(string t) => new(">" + t, t, SearchPrefixes.Commands);
    private async Task<IReadOnlyList<SearchResult>> Run(Query q) => await Provider().QueryAsync(q, CancellationToken.None);

    [Fact]
    public void Metadata()
    {
        var p = Provider();
        p.Id.Should().Be("system");
        p.Prefixes.Should().Equal(">");
        p.ParticipatesInGlobalSearch.Should().BeTrue();
        p.IsFallback.Should().BeFalse();
        p.Weight.Should().Be(0.95);
        p.MaxResultsFor(Global("x")).Should().Be(5);
        p.MaxResultsFor(Prefixed("x")).Should().Be(50);
    }

    [Theory]
    [InlineData("bloquear", "Bloquear")]
    [InlineData("lock", "Bloquear")]
    [InlineData("reboot", "Reiniciar")]
    [InlineData("shutdown", "Apagar")]
    [InlineData("log off", "Cerrar sesión")]
    [InlineData("trash", "Vaciar papelera")]
    [InlineData("configuracion", "Configuración")]
    [InlineData("wifi", "Wi-Fi")]
    [InlineData("task manager", "Administrador de tareas")]
    [InlineData("windows update", "Windows Update")]
    public async Task Matches_titles_and_aliases_ignoring_accents(string text, string expectedTitle)
    {
        var r = await Run(Global(text));
        r.Should().NotBeEmpty();
        r[0].Title.Should().Be(expectedTitle);
    }

    [Fact]
    public async Task Empty_global_query_returns_nothing()
    {
        (await Run(Global(""))).Should().BeEmpty();
    }

    [Fact]
    public async Task Prefix_with_empty_text_lists_all_alphabetically()
    {
        var r = await Run(Prefixed(""));
        r.Count.Should().BeGreaterThan(25);
        var titles = r.Select(x => x.Title).ToList();
        titles.Should().Equal(titles.OrderBy(x => x, StringComparer.Create(new System.Globalization.CultureInfo("es-AR"), true)));
    }

    [Fact]
    public async Task Hibernate_hidden_when_not_available()
    {
        _power.CanHibernate = false;
        (await Run(Prefixed(""))).Should().NotContain(x => x.Title == "Hibernar");
        (await Run(Global("hibernar"))).Should().NotContain(x => x.Title == "Hibernar");
        _power.CanHibernate = true;
        (await Run(Prefixed(""))).Should().Contain(x => x.Title == "Hibernar");
    }

    [Fact]
    public async Task Destructive_flags()
    {
        var all = await Run(Prefixed(""));
        var destructive = all.Where(r => r.Actions[0].Destructive).Select(r => r.Title).ToList();
        destructive.Should().BeEquivalentTo("Reiniciar", "Apagar", "Cerrar sesión", "Vaciar papelera");
    }

    [Fact]
    public async Task Power_actions_invoke_commands()
    {
        var all = await Run(Prefixed(""));
        foreach (var t in new[] { "Bloquear", "Suspender", "Hibernar", "Cerrar sesión", "Reiniciar", "Apagar", "Vaciar papelera" })
            await all.Single(r => r.Title == t).Actions[0].Execute(new ActionContext());
        SpinWait.SpinUntil(() => _power.Calls.Count == 7, 2000);
        _power.Calls.Should().BeEquivalentTo("lock", "sleep", "hibernate", "signout", "restart", "shutdown", "bin");
    }

    [Fact]
    public async Task Settings_uris_are_well_formed()
    {
        var all = await Run(Prefixed(""));
        foreach (var r in all.Where(r => r.Subtitle?.StartsWith("Configuración") == true))
            await r.Actions[0].Execute(new ActionContext());
        _started.Should().NotBeEmpty();
        _started.Should().OnlyContain(p => p.UseShellExecute && p.FileName.StartsWith("ms-settings:"));
        _started.Should().OnlyContain(p => System.Text.RegularExpressions.Regex.IsMatch(p.FileName, "^ms-settings:[a-z0-9-]*$"));
        _started.Select(p => p.FileName).Should().Contain(["ms-settings:network-wifi", "ms-settings:display", "ms-settings:windowsupdate", "ms-settings:startupapps"]);
    }

    [Fact]
    public async Task Exe_and_run_dialog_targets()
    {
        var r = await Run(Prefixed(""));
        await r.Single(x => x.Title == "Administrador de tareas").Actions[0].Execute(new ActionContext());
        await r.Single(x => x.Title == "Panel de control").Actions[0].Execute(new ActionContext());
        await r.Single(x => x.Title == "Ejecutar…").Actions[0].Execute(new ActionContext());
        _started.Select(p => p.FileName).Should().Equal("taskmgr.exe", "control.exe", SystemCommandsProvider.RunDialogTarget);
    }

    [Theory]
    [InlineData(true, "wt.exe")]
    [InlineData(false, "cmd.exe")]
    public async Task Terminal_prefers_wt(bool wt, string expected)
    {
        _wt = wt;
        var r = await Run(Prefixed("terminal"));
        await r[0].Actions[0].Execute(new ActionContext());
        _started.Single().FileName.Should().Be(expected);
    }
}

