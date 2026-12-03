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
    [InlineData("Ctrl+Tab", "inválido")]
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
        foreach (var (id, v) in a) ShortcutValidator.CheckAction(id, v, a).Should().BeNull(id);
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
