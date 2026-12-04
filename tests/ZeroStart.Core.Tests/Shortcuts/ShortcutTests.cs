using FluentAssertions;
using ZeroStart.Core.Clipboard;
using ZeroStart.Core.Search;
using ZeroStart.Core.Settings;
using ZeroStart.Core.Shortcuts;
using ZeroStart.Core.Storage;
using ZeroStart.Core.Tests.Clipboard;
using ZeroStart.Core.Tests.Search;
using static ZeroStart.Core.Tests.Search.FakeProvider;

namespace ZeroStart.Core.Tests.Shortcuts;

public sealed class ShortcutValidatorTests
{
    private static IReadOnlyDictionary<string, string> Defaults() =>
        ShortcutCatalog.Prefixes.ToDictionary(p => p.Id, p => p.Default);

    private static IReadOnlyDictionary<string, string> ActionDefaults() =>
        ShortcutCatalog.Actions.ToDictionary(a => a.Id, a => a.Default);

    [Theory]
    [InlineData("p ")]
    [InlineData("cb ")]
    [InlineData("~")]
    [InlineData("?")]
    [InlineData("..")]
    [InlineData("@")]
    public void Prefix_Valid(string value) =>
        ShortcutValidator.CheckPrefix(ShortcutIds.PrefixClipboard, value, Defaults()).Should().BeNull();

    [Theory]
    [InlineData("", "vacío")]
    [InlineData(" ", "empezar con un espacio")]
    [InlineData(" p", "empezar con un espacio")]
    [InlineData("cb", "terminar en un espacio")]
    [InlineData("a1", "terminar en un espacio")]
    [InlineData("a\t", "espacios comunes")]
    [InlineData("a  ", "seguidos")]
    [InlineData("123456789", "más de")]
    public void Prefix_Invalid(string value, string messagePart) =>
        ShortcutValidator.CheckPrefix(ShortcutIds.PrefixClipboard, value, Defaults()).Should().Contain(messagePart);

    [Fact]
    public void Prefix_Duplicate_IsRejected_ButOwnValueIsIgnored()
    {
        ShortcutValidator.CheckPrefix(ShortcutIds.PrefixClipboard, ">", Defaults()).Should().Contain("Ya lo usa");
        ShortcutValidator.CheckPrefix(ShortcutIds.PrefixClipboard, "cb ", Defaults()).Should().BeNull();
    }

    [Theory]
    [InlineData(">>")]
    [InlineData("/x/")]
    public void Prefix_OneStartingWithAnother_Collides(string value)
    {
        var d = Defaults();
        ShortcutValidator.CheckPrefix(ShortcutIds.PrefixSnippets, value, d).Should().Contain("Choca");
    }

    [Fact]
    public void Prefix_IsPrefixOfAnother_Collides()
    {
        var d = new Dictionary<string, string>(Defaults()) { [ShortcutIds.PrefixCommands] = ">>" };
        ShortcutValidator.CheckPrefix(ShortcutIds.PrefixFiles, ">", d).Should().Contain("Choca");
    }

    [Theory]
    [InlineData("Ctrl+J")]
    [InlineData("Ctrl+Shift+OemComma")]
    [InlineData("Alt+Backspace")]
    [InlineData("Ctrl+Enter")]
    public void Action_Valid(string value) =>
        ShortcutValidator.CheckAction(ShortcutIds.ItemPin, value, ActionDefaults())
            .Should().Be(value == "Ctrl+Enter" ? "Ya lo usa \"Acción secundaria\"." : null);

    [Theory]
    [InlineData("J", "al menos")]
    [InlineData("Enter", "al menos")]
    [InlineData("Ctrl", "inválido")]
    [InlineData("Ctrl+Escape", "inválido")]
    [InlineData("Ctrl+Insert+Tab", "inválido")]
    [InlineData("Ctrl+J+K", "inválido")]
    [InlineData("Ctrl+3", "reservado")]
    public void Action_Invalid(string value, string messagePart) =>
        ShortcutValidator.CheckAction(ShortcutIds.ItemPin, value, ActionDefaults()).Should().Contain(messagePart);

    [Fact]
    public void Action_Duplicate_IsRejected_AcrossAllConcurrentActions()
    {
        var d = ActionDefaults();
        ShortcutValidator.CheckAction(ShortcutIds.WindowClose, "ctrl+k", d).Should().Contain("Abrir el panel de acciones");
        ShortcutValidator.CheckAction(ShortcutIds.LauncherActions, "Ctrl+K", d).Should().BeNull();
    }

    [Fact]
    public void Defaults_AreAllValid_AndDistinct()
    {
        var p = Defaults();
        foreach (var (id, v) in p) ShortcutValidator.CheckPrefix(id, v, p).Should().BeNull(id);
        var a = ActionDefaults();
        // Default vacío = sin atajo por defecto: no se valida (no figura en el mapa efectivo).
        foreach (var (id, v) in a.Where(kv => kv.Value.Length > 0)) ShortcutValidator.CheckAction(id, v, a).Should().BeNull(id);
    }

    [Theory]
    [InlineData("Ctrl+Shift+Enter", "Ctrl+Shift+Enter")]
    [InlineData("shift+ctrl+k", "Ctrl+Shift+K")]
    [InlineData("Ctrl+Return", "Ctrl+Enter")]
    [InlineData("Ctrl+Back", "Ctrl+Backspace")]
    [InlineData("Alt+f5", "Alt+F5")]
    [InlineData("Ctrl+OemComma", "Ctrl+OemComma")]
    public void ShortcutText_Canonicalizes(string input, string expected)
    {
        ShortcutText.TryParse(input, out var s).Should().BeTrue();
        ShortcutText.Format(s).Should().Be(expected);
    }
}

public sealed class FileActionShortcutTests
{
    private static IReadOnlyDictionary<string, string> Effective() =>
        ShortcutCatalog.Actions.ToDictionary(a => a.Id, a => a.Default);

    [Fact]
    public void NewDefaults_AreTheOnesInTheDesign()
    {
        string D(string id) => ShortcutCatalog.FindAction(id)!.Default;
        D(ShortcutIds.FileRename).Should().Be("F2");
        D(ShortcutIds.FileProperties).Should().Be("Alt+Enter");
        D(ShortcutIds.FileDelete).Should().Be("Ctrl+Shift+Delete");
        D(ShortcutIds.FileMoreOptions).Should().Be("Shift+F10");
        foreach (var id in new[] { ShortcutIds.FileCopy, ShortcutIds.FileCut, ShortcutIds.FileOpenWith, ShortcutIds.FileOpenTerminal,
                     ShortcutIds.FileEditNotepad, ShortcutIds.FileCreateShortcut, ShortcutIds.FilePinQuickAccess })
            D(id).Should().BeEmpty(id);
        ShortcutCatalog.FindAction(ShortcutIds.FileRename)!.AllowNoModifier.Should().BeTrue();
        ShortcutCatalog.FindAction(ShortcutIds.FileMoreOptions)!.AllowNoModifier.Should().BeTrue();
    }

    [Fact]
    public void Explore_DefaultsToTab_WithoutModifier_AndTabParses()
    {
        var def = ShortcutCatalog.FindAction(ShortcutIds.FileExplore)!;
        def.Default.Should().Be("Tab");
        def.AllowNoModifier.Should().BeTrue();
        ShortcutText.TryParse("Tab", out var s).Should().BeTrue();
        s.Should().Be(new Shortcut(false, false, false, "Tab"));
        ShortcutValidator.CheckAction(ShortcutIds.FileExplore, "Tab", Effective()).Should().BeNull();
        // Otras acciones siguen necesitando modificador: Tab solo no se puede asignar a Anclar.
        ShortcutValidator.CheckAction(ShortcutIds.ItemPin, "Tab", Effective()).Should().Contain("al menos");
    }

    [Fact]
    public void NewDefaults_DoNotCollideWithAnyOtherAction_AndIdsAreUnique()
    {
        ShortcutCatalog.Actions.Select(a => a.Id).Should().OnlyHaveUniqueItems();
        var assigned = ShortcutCatalog.Actions.Where(a => a.Default.Length > 0)
            .Select(a => { ShortcutText.TryParse(a.Default, out var s).Should().BeTrue(a.Id); return ShortcutText.Format(s); }).ToList();
        assigned.Should().OnlyHaveUniqueItems();
        var eff = Effective();
        foreach (var a in ShortcutCatalog.Actions.Where(a => a.Default.Length > 0))
            ShortcutValidator.CheckAction(a.Id, a.Default, eff).Should().BeNull(a.Id);
    }

    [Fact]
    public void NoNewDefault_UsesTextBoxKeys()
    {
        var banned = new[] { "Ctrl+C", "Ctrl+X", "Ctrl+V", "Ctrl+A", "Ctrl+Z", "Delete", "Backspace" };
        foreach (var a in ShortcutCatalog.Actions.Where(a => a.Default.Length > 0))
            banned.Should().NotContain(a.Default, a.Id);
    }

    [Fact]
    public void ExistingShortcuts_AreRejectedForNewActions_AndViceVersa()
    {
        var eff = Effective();
        ShortcutValidator.CheckAction(ShortcutIds.FileMoreOptions, "F2", eff).Should().Contain("Cambiar nombre");
        ShortcutValidator.CheckAction(ShortcutIds.FileCopy, "Alt+Enter", eff).Should().Contain("Propiedades");
        ShortcutValidator.CheckAction(ShortcutIds.FileCopy, "Ctrl+O", eff).Should().Contain("Abrir ubicación");
        ShortcutValidator.CheckAction(ShortcutIds.ItemPin, "Shift+F10", eff).Should().Contain("Mostrar más opciones");
        ShortcutValidator.CheckAction(ShortcutIds.FileCopy, "Ctrl+Shift+Delete", eff).Should().Contain("Eliminar");
        // Un atajo libre sí se puede asignar a una acción sin atajo.
        ShortcutValidator.CheckAction(ShortcutIds.FileCopy, "Ctrl+Shift+Insert", eff).Should().BeNull();
    }

    [Fact]
    public void WithoutModifier_OnlyForTheActionsThatAllowIt()
    {
        var eff = Effective();
        ShortcutValidator.CheckAction(ShortcutIds.FileRename, "F3", eff).Should().BeNull();
        ShortcutValidator.CheckAction(ShortcutIds.FileMoreOptions, "F10", eff).Should().BeNull();
        ShortcutValidator.CheckAction(ShortcutIds.FileCopy, "F3", eff).Should().Contain("al menos");
    }

    [Fact]
    public void Map_UnassignedActionsHaveNoShortcut_AndOverridesApply()
    {
        var m = ShortcutMap.Default;
        m.Optional(ShortcutIds.FileCopy).Should().BeNull();
        m.ActionText(ShortcutIds.FileCopy).Should().BeEmpty();
        m.Optional(ShortcutIds.FileRename).Should().Be(new Shortcut(false, false, false, "F2"));
        m.Optional(ShortcutIds.FileMoreOptions).Should().Be(new Shortcut(false, true, false, "F10"));
        m.For(ShortcutIds.ItemPin).Should().Be(new Shortcut(true, false, false, "P"));

        string dir = Path.Combine(Path.GetTempPath(), "zs-fas-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new SettingsStore(Path.Combine(dir, "settings.json"));
            store.Update(s => s with { Shortcuts = new ShortcutSettings { Actions = new Dictionary<string, string>
                { [ShortcutIds.FileCopy] = "Ctrl+Shift+Insert", [ShortcutIds.FileCut] = "F2" } } });
            var map = new ShortcutMap(store);
            map.Optional(ShortcutIds.FileCopy).Should().Be(new Shortcut(true, true, false, "Insert"));
            map.Optional(ShortcutIds.FileCut).Should().BeNull("F2 choca con Cambiar nombre: el override inválido se ignora");
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }
}

public sealed class ShortcutMapTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "zs-sm-" + Guid.NewGuid().ToString("N"));
    private string FilePath => Path.Combine(_dir, "settings.json");
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    private static AppSettings With(Dictionary<string, string>? prefixes = null, Dictionary<string, string>? actions = null) =>
        new() { Shortcuts = new ShortcutSettings { Prefixes = prefixes ?? [], Actions = actions ?? [] } };

    [Fact]
    public void Defaults_MatchCatalog()
    {
        var map = ShortcutMap.Default;
        map.Prefix(ShortcutIds.PrefixClipboard).Should().Be("cb ");
        map.Prefix(ShortcutIds.PrefixCommands).Should().Be(">");
        map.For(ShortcutIds.LauncherActions).Should().Be(new Shortcut(true, false, false, "K"));
        map.For(ShortcutIds.LauncherSettings).Should().Be(new Shortcut(true, false, false, "OemComma"));
        map.For(ShortcutIds.AppRunAsAdmin).Should().Be(new Shortcut(true, true, false, "Enter"));
        map.For(ShortcutIds.ClipboardDelete).Should().Be(new Shortcut(true, false, false, "Backspace"));
        map.ChipFor("cb hola").Should().Be("Portapapeles");
        map.ChipFor("  > reiniciar").Should().Be("Comandos");
        map.ChipFor("hola").Should().BeNull();
    }

    [Fact]
    public void Overrides_AreApplied_AndInvalidOnesFallBackToDefault()
    {
        var store = new SettingsStore(FilePath);
        store.Update(_ => With(
            new() { [ShortcutIds.PrefixClipboard] = "p ", [ShortcutIds.PrefixFiles] = "x" /* inválido */, [ShortcutIds.PrefixSnippets] = ">" /* choca */ },
            new() { [ShortcutIds.ItemPin] = "Ctrl+J", [ShortcutIds.WindowClose] = "Ctrl+K" /* duplicado */, [ShortcutIds.CopyExtra] = "C" /* sin modificador */ }));
        var map = new ShortcutMap(store);
        map.Prefix(ShortcutIds.PrefixClipboard).Should().Be("p ");
        map.Prefix(ShortcutIds.PrefixFiles).Should().Be("/");
        map.Prefix(ShortcutIds.PrefixSnippets).Should().Be("!");
        map.For(ShortcutIds.ItemPin).Should().Be(new Shortcut(true, false, false, "J"));
        map.For(ShortcutIds.WindowClose).Should().Be(new Shortcut(true, false, false, "W"));
        map.For(ShortcutIds.CopyExtra).Should().Be(new Shortcut(true, true, false, "C"));
        map.ChipFor("p hola").Should().Be("Portapapeles");
        map.ChipFor("cb hola").Should().BeNull();
    }

    [Fact]
    public void Changed_FiresOnlyWhenEffectiveValuesChange()
    {
        var store = new SettingsStore(FilePath);
        var map = new ShortcutMap(store);
        int fired = 0;
        map.Changed += () => fired++;

        store.Update(s => s with { Pinned = ["app:x"] });
        fired.Should().Be(0);

        store.Update(_ => With(new() { [ShortcutIds.PrefixWindows] = "v " }));
        fired.Should().Be(1);
        map.Prefix(ShortcutIds.PrefixWindows).Should().Be("v ");
        map.Prefixes(ShortcutIds.PrefixWindows).Should().Equal("v ");

        store.Update(s => s with { Pinned = [] });
        fired.Should().Be(1);

        store.Update(_ => With());
        fired.Should().Be(2);
        map.Prefix(ShortcutIds.PrefixWindows).Should().Be("w ");
    }

    [Fact]
    public void Validate_UsesCurrentEffectiveValues()
    {
        var store = new SettingsStore(FilePath);
        var map = new ShortcutMap(store);
        map.ValidatePrefix(ShortcutIds.PrefixFiles, "cb ").Should().Contain("Ya lo usa");
        store.Update(_ => With(new() { [ShortcutIds.PrefixClipboard] = "p " }));
        map.ValidatePrefix(ShortcutIds.PrefixFiles, "cb ").Should().BeNull();
        map.ValidateAction(ShortcutIds.ItemPin, "Ctrl+K").Should().Contain("Ya lo usa");
    }

    [Fact]
    public void OldSettingsFile_WithoutShortcuts_LoadsWithDefaults()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(FilePath, """{ "general": { "alternateHotkey": "Alt+Space", "onboardingDone": true }, "pinned": ["app:a"] }""");
        var s = new SettingsStore(FilePath).Load();
        s.Shortcuts.Should().NotBeNull();
        s.Shortcuts.Prefixes.Should().BeEmpty();
        s.Shortcuts.Actions.Should().BeEmpty();
        new ShortcutMap(new SettingsStore(FilePath)).Prefix(ShortcutIds.PrefixClipboard).Should().Be("cb ");
    }

    [Fact]
    public void Shortcuts_RoundTripThroughFile()
    {
        var store = new SettingsStore(FilePath);
        store.Update(_ => With(new() { [ShortcutIds.PrefixClipboard] = "p " }, new() { [ShortcutIds.ItemPin] = "Ctrl+J" }));
        var loaded = new SettingsStore(FilePath).Load();
        loaded.Shortcuts.Prefixes[ShortcutIds.PrefixClipboard].Should().Be("p ");
        loaded.Shortcuts.Actions[ShortcutIds.ItemPin].Should().Be("Ctrl+J");
    }

    [Fact]
    public void NullDictionariesInFile_AreTolerated()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(FilePath, """{ "shortcuts": { "prefixes": null, "actions": null } }""");
        var map = new ShortcutMap(new SettingsStore(FilePath).Also(s => s.Load()));
        map.Prefix(ShortcutIds.PrefixFiles).Should().Be("/");
    }
}

internal static class StoreExt
{
    public static SettingsStore Also(this SettingsStore s, Action<SettingsStore> a) { a(s); return s; }
}

public sealed class ShortcutEngineTests : IAsyncLifetime
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "zs-sme-" + Guid.NewGuid().ToString("N"));
    private FrecencyStore _frecency = null!;

    public Task InitializeAsync()
    {
        _frecency = new FrecencyStore(new Database(Path.Combine(_dir, "t.db")));
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        await _frecency.DisposeAsync();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(_dir, true); } catch { }
    }

    [Fact]
    public async Task ChangingAPrefix_ReroutesLiveWithoutRebuildingTheEngine()
    {
        var store = new SettingsStore(Path.Combine(_dir, "settings.json"));
        var map = new ShortcutMap(store);
        var clip = new FakeProvider("clipboard", (_, _) => new([R("c1", "Portapapeles", 0.9)])) { ParticipatesInGlobalSearch = false };
        // El provider de prueba lee su prefijo del mismo map, igual que los reales.
        var provider = new MapPrefixProvider(clip, map, ShortcutIds.PrefixClipboard);
        var engine = new SearchEngine([provider], _frecency, null, map);

        (await engine.SearchAsync("cb hola", default)).Items.Should().HaveCount(1);
        provider.Inner.Received.Last().Prefix.Should().Be("cb ");

        store.Update(_ => new AppSettings { Shortcuts = new ShortcutSettings { Prefixes = new Dictionary<string, string> { [ShortcutIds.PrefixClipboard] = "p " } } });

        provider.Inner.Received.Clear();
        (await engine.SearchAsync("p hola", default)).Items.Should().HaveCount(1);
        provider.Inner.Received.Single().Prefix.Should().Be("p ");
        provider.Inner.Received.Single().Text.Should().Be("hola");

        provider.Inner.Received.Clear();
        (await engine.SearchAsync("cb hola", default)).Items.Should().BeEmpty();
        provider.Inner.Received.Should().BeEmpty();
    }

    private sealed class MapPrefixProvider(FakeProvider inner, ShortcutMap map, string id) : ISearchProvider
    {
        public FakeProvider Inner { get; } = inner;
        public string Id => Inner.Id;
        public IReadOnlyList<string> Prefixes => map.Prefixes(id);
        public bool ParticipatesInGlobalSearch => Inner.ParticipatesInGlobalSearch;
        public double Weight => Inner.Weight;
        public int MaxResults => Inner.MaxResults;
        public bool IsFallback => Inner.IsFallback;
        public ValueTask<IReadOnlyList<SearchResult>> QueryAsync(Query q, CancellationToken ct) => Inner.QueryAsync(q, ct);
    }
}

public sealed class ShortcutProviderTests : ClipboardTestBase
{
    private sealed class NoPaste : IPasteService
    {
        public Task PasteTextAsync(string text, bool restoreOriginal = false) => Task.CompletedTask;
        public Task PasteTextToForegroundAsync(string text, bool restoreOriginal = false, Action? beforePaste = null) => Task.CompletedTask;
        public Task PasteImageAsync(string pngPath, bool restoreOriginal = false) => Task.CompletedTask;
        public Task PasteFilesAsync(IReadOnlyList<string> paths, bool restoreOriginal = false) => Task.CompletedTask;
        public Task CopyAsync(ClipboardEntry entry) => Task.CompletedTask;
    }

    [Fact]
    public async Task ClipboardProvider_UsesMapForPrefixAndActionShortcuts()
    {
        AddText("hola");
        var dir = Path.Combine(Path.GetTempPath(), "zs-smp-" + Guid.NewGuid().ToString("N"));
        try
        {
            var settings = new SettingsStore(Path.Combine(dir, "settings.json"));
            var map = new ShortcutMap(settings);
            var p = new ClipboardProvider(Store, new NoPaste(), () => Now, map);

            p.Prefixes.Should().Equal("cb ");
            var before = (await p.QueryAsync(new Query("cb ", "", "cb "), default)).Single().Actions;
            before.Select(a => a.Shortcut).Should().Contain(new Shortcut(true, true, false, "P"));

            settings.Update(_ => new AppSettings
            {
                Shortcuts = new ShortcutSettings
                {
                    Prefixes = new Dictionary<string, string> { [ShortcutIds.PrefixClipboard] = "p " },
                    Actions = new Dictionary<string, string> { [ShortcutIds.ClipboardPin] = "Ctrl+Shift+J", [ShortcutIds.LauncherSecondary] = "Ctrl+Shift+Space" },
                },
            });

            p.Prefixes.Should().Equal("p ");
            var actions = (await p.QueryAsync(new Query("p ", "", "p "), default)).Single().Actions;
            actions.Select(a => a.Shortcut).Should().Contain(new Shortcut(true, true, false, "J"));
            actions.Select(a => a.Shortcut).Should().Contain(new Shortcut(true, true, false, "Space"));
            actions.Select(a => a.Shortcut).Should().NotContain(new Shortcut(true, true, false, "P"));
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }
}
