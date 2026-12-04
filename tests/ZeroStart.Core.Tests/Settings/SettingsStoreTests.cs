using FluentAssertions;
using ZeroStart.Core.Settings;

namespace ZeroStart.Core.Tests.Settings;

public sealed class SettingsStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "zs-set-" + Guid.NewGuid().ToString("N"));
    private string FilePath => Path.Combine(_dir, "settings.json");

    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    [Fact]
    public void Missing_ReturnsDefaults_WithoutWriting()
    {
        var store = new SettingsStore(FilePath);
        var s = store.Load();
        File.Exists(FilePath).Should().BeFalse();
        s.General.WinKeyEnabled.Should().BeTrue();
        s.General.AlternateHotkey.Should().Be("Alt+Space");
        s.General.LaunchAtStartup.Should().BeTrue();
        s.General.Theme.Should().Be("System");
        s.Web.DefaultEngine.Should().Be("Google");
        s.Web.Engines.Select(e => e.Name).Should().Equal("Google", "DuckDuckGo", "Bing", "YouTube", "GitHub");
        s.Web.Engines.Single(e => e.Name == "YouTube").Keyword.Should().Be("yt");
        s.Web.Engines.Single(e => e.Name == "GitHub").Keyword.Should().Be("gh");
        s.Files.Exclusions.Should().Equal("AppData", "node_modules", ".git", "bin", "obj");
        s.Files.ResolveIndexedFolders().Should().Equal(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        s.Clipboard.Should().BeEquivalentTo(new ClipboardSettings());
        s.Clipboard.MaxEntries.Should().Be(500);
        s.Clipboard.MaxDays.Should().Be(30);
        s.Clipboard.ExcludedApps.Should().Contain("KeePassXC.exe");
        s.Windows.Hotkeys.Should().BeEmpty();
    }

    [Fact]
    public void Missing_OnboardingNotDone()
    {
        new SettingsStore(FilePath).Load().General.OnboardingDone.Should().BeFalse();
    }

    [Fact]
    public void IndexMode_DefaultsToLight_AlsoForOldSettingsAndUnknownValues()
    {
        new SettingsStore(FilePath).Load().Files.ResolveIndexMode().Should().Be("Light");

        Directory.CreateDirectory(_dir);
        File.WriteAllText(FilePath, "{ \"files\": { \"indexedFolders\": [\"C:/x\"], \"exclusions\": [\"bin\"] } }");
        var old = new SettingsStore(FilePath).Load();
        old.Files.ResolveIndexMode().Should().Be("Light");
        old.Files.IndexedFolders.Should().Equal("C:/x");

        File.WriteAllText(FilePath, "{ \"files\": { \"indexMode\": \"Full\" } }");
        new SettingsStore(FilePath).Load().Files.ResolveIndexMode().Should().Be("Full");

        File.WriteAllText(FilePath, "{ \"files\": { \"indexMode\": \"Todo\" } }");
        new SettingsStore(FilePath).Load().Files.ResolveIndexMode().Should().Be("Light");
    }

    [Fact]
    public void IncludeSystemFolders_DefaultsToFalse_AlsoForOldSettings()
    {
        new SettingsStore(FilePath).Load().Files.IncludeSystemFolders.Should().BeFalse();

        Directory.CreateDirectory(_dir);
        File.WriteAllText(FilePath, "{ \"files\": { \"indexMode\": \"Full\" } }");
        new SettingsStore(FilePath).Load().Files.IncludeSystemFolders.Should().BeFalse();

        File.WriteAllText(FilePath, "{ \"files\": { \"indexMode\": \"Full\", \"includeSystemFolders\": true } }");
        new SettingsStore(FilePath).Load().Files.IncludeSystemFolders.Should().BeTrue();
    }

    [Fact]
    public void Utf8Bom_IsAccepted_NotQuarantined()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(FilePath, "{ \"general\": { \"winKeyEnabled\": false, \"onboardingDone\": true } }",
            new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        var s = new SettingsStore(FilePath).Load();
        s.General.WinKeyEnabled.Should().BeFalse();
        s.General.OnboardingDone.Should().BeTrue();
        Directory.GetFiles(_dir, "settings.corrupt-*").Should().BeEmpty();
    }

    [Fact]
    public void ExistingFileWithoutOnboardingProperty_CountsAsDone()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(FilePath, "{ \"general\": { \"winKeyEnabled\": false } }");
        var s = new SettingsStore(FilePath).Load();
        s.General.OnboardingDone.Should().BeTrue();
        s.General.WinKeyEnabled.Should().BeFalse();
    }

    [Fact]
    public void ExistingFileWithoutGeneral_CountsAsDone()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(FilePath, "{ \"pinned\": [] }");
        new SettingsStore(FilePath).Load().General.OnboardingDone.Should().BeTrue();
    }

    [Fact]
    public void ExistingFileWithOnboardingFalse_StaysFalse()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(FilePath, "{ \"general\": { \"onboardingDone\": false } }");
        new SettingsStore(FilePath).Load().General.OnboardingDone.Should().BeFalse();
    }

    [Fact]
    public void OnboardingDone_RoundtripsOnceSaved()
    {
        var store = new SettingsStore(FilePath);
        store.Save(store.Load() with { General = store.Current.General with { OnboardingDone = true } });
        new SettingsStore(FilePath).Load().General.OnboardingDone.Should().BeTrue();
    }

    [Fact]
    public void Roundtrip_PreservesEverything_AndIsIndentedCamelCase()
    {
        var store = new SettingsStore(FilePath);
        var changed = new List<AppSettings>();
        store.Changed += changed.Add;

        var saved = store.Update(s => s with
        {
            General = s.General with { Theme = "Dark", WinKeyEnabled = false },
            Pinned = ["a", "b"],
            CategoryOverrides = new Dictionary<string, string> { ["x"] = "Juegos" },
            HiddenCategories = ["Otros"],
            CategoryOrder = ["Juegos", "Desarrollo"],
            Quicklinks = [new Quicklink("Mapas", "map", "https://maps/{query}")],
            Snippets = [new Snippet("Mail", ";mail", "a@b.c")],
            Windows = new WindowsSettings { Hotkeys = new Dictionary<string, string> { ["left"] = "Ctrl+Alt+Left" } },
        });
        changed.Should().ContainSingle().Which.Should().BeSameAs(saved);

        string json = File.ReadAllText(FilePath);
        json.Should().Contain("\"winKeyEnabled\": false").And.Contain("\n");

        var loaded = new SettingsStore(FilePath).Load();
        loaded.General.Theme.Should().Be("Dark");
        loaded.General.WinKeyEnabled.Should().BeFalse();
        loaded.Pinned.Should().Equal("a", "b");
        loaded.CategoryOverrides.Should().Equal(new Dictionary<string, string> { ["x"] = "Juegos" });
        loaded.HiddenCategories.Should().Equal("Otros");
        loaded.CategoryOrder.Should().Equal("Juegos", "Desarrollo");
        loaded.Quicklinks.Should().Equal(saved.Quicklinks);
        loaded.Snippets.Should().Equal(saved.Snippets);
        loaded.Windows.Hotkeys["left"].Should().Be("Ctrl+Alt+Left");
        loaded.Web.Engines.Should().HaveCount(5);
    }

    [Fact]
    public void PartialFile_FillsMissingWithDefaults()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(FilePath, """{ "general": { "theme": "Light" } }""");
        var s = new SettingsStore(FilePath).Load();
        s.General.Theme.Should().Be("Light");
        s.General.AlternateHotkey.Should().Be("Alt+Space");
        s.Clipboard.MaxEntries.Should().Be(500);
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("")]
    [InlineData("null")]
    public void Corrupt_IsRenamed_AndDefaultsUsed(string content)
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(FilePath, content);
        var store = new SettingsStore(FilePath);
        var s = store.Load();

        s.Should().BeEquivalentTo(new AppSettings());
        File.Exists(FilePath).Should().BeFalse();
        Directory.GetFiles(_dir, "settings.corrupt-*.json").Should().ContainSingle()
            .Which.Should().Match("*settings.corrupt-*.json");
        File.ReadAllText(Directory.GetFiles(_dir, "settings.corrupt-*.json")[0]).Should().Be(content);
    }

    [Fact]
    public void Save_IsAtomic_LeavesNoTempFile_AndOverwrites()
    {
        var store = new SettingsStore(FilePath);
        store.Save(new AppSettings());
        store.Update(s => s with { Pinned = ["z"] });
        Directory.GetFiles(_dir).Select(Path.GetFileName).Should().Equal("settings.json");
        new SettingsStore(FilePath).Load().Pinned.Should().Equal("z");
    }

    [Fact]
    public void ConcurrentUpdates_AreNotLost()
    {
        var store = new SettingsStore(FilePath);
        Parallel.For(0, 40, i => store.Update(s => s with { Pinned = [.. s.Pinned, i.ToString()] }));
        store.Current.Pinned.Should().HaveCount(40);
        new SettingsStore(FilePath).Load().Pinned.Should().HaveCount(40);
    }

    [Fact]
    public void OldFileWithoutSnippetOptions_LoadsWithDefaults()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(FilePath, """
            { "snippets": [ { "name": "Correo", "keyword": ";mail", "text": "a@b.c" } ], "pinned": ["x"] }
            """);
        var s = new SettingsStore(FilePath).Load();
        s.Snippets.Should().ContainSingle().Which.Keyword.Should().Be(";mail");
        s.Pinned.Should().Equal("x");
        s.SnippetOptions.Should().NotBeNull();
        s.SnippetOptions.AutoExpand.Should().BeTrue();
        s.SnippetOptions.ExcludedApps.Should().Equal("KeePassXC.exe", "1Password.exe", "Bitwarden.exe");
    }

    [Fact]
    public void SnippetOptions_PartialObject_KeepsOtherDefaults_AndRoundtrips()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(FilePath, """{ "snippetOptions": { "autoExpand": false } }""");
        var store = new SettingsStore(FilePath);
        var s = store.Load();
        s.SnippetOptions.AutoExpand.Should().BeFalse();
        s.SnippetOptions.ExcludedApps.Should().Contain("KeePassXC.exe");

        store.Update(x => x with { SnippetOptions = new SnippetOptions { AutoExpand = true, ExcludedApps = ["a.exe"] } });
        var again = new SettingsStore(FilePath).Load();
        again.SnippetOptions.AutoExpand.Should().BeTrue();
        again.SnippetOptions.ExcludedApps.Should().Equal("a.exe");
    }
}
