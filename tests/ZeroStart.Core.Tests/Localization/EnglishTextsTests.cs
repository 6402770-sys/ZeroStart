using FluentAssertions;
using ZeroStart.Core.Apps;
using ZeroStart.Core.Clipboard;
using ZeroStart.Core.Commands;
using ZeroStart.Core.Files;
using ZeroStart.Core.Home;
using ZeroStart.Core.Localization;
using ZeroStart.Core.Search;
using ZeroStart.Core.Shortcuts;
using ZeroStart.Core.Windows;

namespace ZeroStart.Core.Tests.Localization;

/// <summary>Los textos visibles de Core en inglés, y que lo buscable responda en los dos idiomas sea cual sea el de la interfaz.</summary>
[Collection(EnglishCollection.Name)]
public sealed class EnglishTextsTests
{
    private sealed class NoClipboard : IClipboardWriter
    {
        public Task SetTextAsync(string text) => Task.CompletedTask;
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

    private static FileActions Actions() => new(null, new NoClipboard(), _ => { }, null, new Files.FakeShell());

    private static async Task<IReadOnlyList<SearchResult>> Search(string text) =>
        await new SystemCommandsProvider(new NoPower(), _ => { }, () => true).QueryAsync(new Query(text, text), CancellationToken.None);

    [Fact]
    public void FolderActions_InEnglish()
    {
        try
        {
            L.Set(Lang.En);
            Actions().Build(@"C:\Users\x\Docs", isDir: true).Select(a => a.Title).Should().Equal(
                "Open", "Explore in ZeroStart", "Open in Terminal",
                "Copy as path", "Copy", "Cut",
                "Rename", "Pin to Quick access", "Create shortcut", "Delete",
                "Properties", "Show more options");
            Actions().Build(@"C:\x\notes.txt", isDir: false).Select(a => a.Title).Should().Equal(
                "Open", "Open with…", "Open file location", "Edit in Notepad",
                "Copy as path", "Copy", "Cut", "Rename", "Create shortcut", "Delete",
                "Properties", "Show more options");
            FileActions.ExploreTitle.Should().Be("Explore in ZeroStart");
        }
        finally { L.Set(Lang.Es); }
        FileActions.ExploreTitle.Should().Be("Explorar en ZeroStart");
    }

    [Fact]
    public void FolderListing_InEnglish()
    {
        try
        {
            L.Set(Lang.En);
            var now = new DateTime(2026, 12, 4, 12, 0, 0, DateTimeKind.Utc);
            FolderListing.Subtitle(new FolderEntry("a.bin", false, 1_258_291, now.AddDays(-3)), now).Should().Be("1.2 MB · modified 3 days ago");
            FolderListing.Subtitle(new FolderEntry("d", true, 0, now.AddHours(-30)), now).Should().Be("Folder · modified yesterday");
            FolderListing.Subtitle(new FolderEntry("d", true, 0, now.AddSeconds(-5)), now).Should().Be("Folder · modified just now");
            FolderListing.Subtitle(new FolderEntry("d", true, 0, now.AddHours(-3)), now).Should().Be("Folder · modified 3 h ago");
            FolderListing.Subtitle(new FolderEntry("d", true, 0, now.AddDays(-400)), now).Should().Be("Folder · modified 13 months ago");

            FolderListing.Header(@"C:\Work", 1, new FolderContents(@"C:\Work", [new("a", false, 1, now)], 1)).Should().Be("Work · 1 item");
            FolderListing.Header(@"C:\Work", 2, new FolderContents(@"C:\Work", [new("a", false, 1, now), new("b", false, 1, now)], 2)).Should().Be("Work · 2 items");
            var many = new FolderContents(@"C:\Work", Enumerable.Range(0, 5000).Select(i => new FolderEntry("f" + i, false, 1, now)).ToList(), 21127);
            FolderListing.Header(@"C:\Work", 5000, many).Should().Be("Work · Showing 5,000 of 21,127…");

            FolderListing.EmptyMessage(new FolderContents(@"C:\x", [], 0, FolderError.NotFound)).Should().Be("The folder does not exist.");
            FolderListing.EmptyMessage(new FolderContents(@"C:\x", [], 0, FolderError.AccessDenied)).Should().Be("You do not have permission to view this folder.");
            FolderListing.EmptyMessage(new FolderContents(@"C:\x", [], 0)).Should().Be("Empty folder.");
        }
        finally { L.Set(Lang.Es); }
    }

    [Fact]
    public void RelativeTime_InEnglish()
    {
        var now = new DateTimeOffset(2026, 12, 4, 12, 0, 0, TimeSpan.Zero);
        try
        {
            L.Set(Lang.En);
            RelativeTime.Format(now.AddMinutes(-5), now).Should().Be("5 min ago");
            RelativeTime.Format(now.AddHours(-30), now).Should().Be("yesterday");
            RelativeTime.Format(now.AddSeconds(-3), now).Should().Be("just now");
        }
        finally { L.Set(Lang.Es); }
        RelativeTime.Format(now.AddMinutes(-5), now).Should().Be("hace 5 min");
    }

    [Fact]
    public void Greeting_InEnglish()
    {
        try
        {
            L.Set(Lang.En);
            Greeting.ForHour(9).Should().Be("Good morning");
            Greeting.ForHour(15).Should().Be("Good afternoon");
            Greeting.ForHour(23).Should().Be("Good evening");
            var now = new DateTime(2026, 12, 3, 15, 42, 0);
            Greeting.Compose(now, "Juan Pérez").Should().Be("Good afternoon, Juan");
            Greeting.DateText(now).Should().Be("Thursday, December 3 · 3:42 PM");
        }
        finally { L.Set(Lang.Es); }
        Greeting.DateText(new DateTime(2026, 12, 3, 15, 42, 0)).Should().Be("jueves 3 de diciembre · 15:42");
    }

    [Fact]
    public async Task SystemCommand_FoundByEnglishKeyword_WithSpanishUi()
    {
        (await Search("shutdown")).Should().Contain(r => r.Id == "cmd:shutdown" && r.Title == "Apagar");
        (await Search("shut down")).Should().Contain(r => r.Id == "cmd:shutdown" && r.Title == "Apagar");
        (await Search("airplane mode")).Should().Contain(r => r.Id == "cmd:airplane" && r.Title == "Modo avión");
        (await Search("Bluetooth & devices")).Should().Contain(r => r.Id == "cmd:bluetooth" && r.Title == "Bluetooth y dispositivos");
    }

    [Fact]
    public async Task SystemCommand_FoundBySpanishKeyword_WithEnglishUi()
    {
        try
        {
            L.Set(Lang.En);
            var shutdown = (await Search("apagar")).Single(r => r.Id == "cmd:shutdown");
            shutdown.Title.Should().Be("Shut down");
            shutdown.Subtitle.Should().Be("Shut down the computer");
            shutdown.Actions[0].Title.Should().Be("Shut down");
            (await Search("shutdown")).Should().Contain(r => r.Id == "cmd:shutdown");
            (await Search("vaciar papelera")).Should().Contain(r => r.Id == "cmd:recyclebin" && r.Title == "Empty Recycle Bin");
            (await Search("modo avion")).Should().Contain(r => r.Id == "cmd:airplane" && r.Title == "Airplane mode");
            (await Search("efectos visuales")).Should().Contain(r => r.Id == "cmd:visualeffects" && r.Subtitle == "Settings › Accessibility › Visual effects");
            SystemCommandsProvider.SectionName.Should().Be("Commands");
        }
        finally { L.Set(Lang.Es); }
        (await Search("efectos visuales")).Should().Contain(r => r.Id == "cmd:visualeffects" && r.Subtitle == "Configuración › Accesibilidad › Efectos visuales");
        SystemCommandsProvider.SectionName.Should().Be("Comandos");
    }

    [Fact]
    public void WindowsSettingsCatalog_FollowsTheLanguage_AndKeepsBothTitlesSearchable()
    {
        try
        {
            L.Set(Lang.En);
            var s = WindowsSettingsCatalog.All.Single(x => x.Id == "bluetooth");
            s.Title.Should().Be("Bluetooth & devices");
            s.Aliases.Should().Contain("Bluetooth y dispositivos");
            WindowsSettingsCatalog.All.Single(x => x.Id == "accessibility").Subtitle.Should().Be("Settings › Accessibility");
        }
        finally { L.Set(Lang.Es); }
        var es = WindowsSettingsCatalog.All.Single(x => x.Id == "bluetooth");
        es.Title.Should().Be("Bluetooth y dispositivos");
        es.Aliases.Should().Contain("Bluetooth & devices");
    }

    [Fact]
    public void WindowCommands_FollowTheLanguage_AndKeepBothTitlesSearchable()
    {
        try
        {
            L.Set(Lang.En);
            var c = WindowCommandCatalog.Find("window.left-half")!;
            c.Title.Should().Be("Left half");
            c.Aliases.Should().Contain("Mitad izquierda");
            WindowCommandCatalog.Find("window.topmost")!.Title.Should().Be("Always on top (toggle)");
        }
        finally { L.Set(Lang.Es); }
        var es = WindowCommandCatalog.Find("window.left-half")!;
        es.Title.Should().Be("Mitad izquierda");
        es.Aliases.Should().Contain("Left half");
    }

    [Fact]
    public void Shortcuts_PrefixesActionsAndValidation_InEnglish()
    {
        try
        {
            L.Set(Lang.En);
            ShortcutCatalog.FindAction(ShortcutIds.FileRename)!.Title.Should().Be("Rename");
            ShortcutCatalog.FindPrefix(ShortcutIds.PrefixClipboard)!.Title.Should().Be("Clipboard");
            ShortcutMap.Default.ChipFor("> shutdown").Should().Be("Commands");
            ShortcutMap.Default.ValidatePrefix(ShortcutIds.PrefixFiles, "").Should().Be("The prefix cannot be empty.");
            ShortcutMap.Default.ValidateAction(ShortcutIds.FileCopy, "Ctrl+Shift+C").Should().Be("Already used by \"Copy path, URL or expression\".");
            FileRename.ValidateName("  ").Should().Be("Enter a name.");
            SearchSections.Calculator.Should().Be("Calculator");
            Categories.DisplayName("Desarrollo").Should().Be("Development");
            Categories.DisplayName("Mi categoría").Should().Be("Mi categoría");
            Categories.CanonicalName("Development").Should().Be("Desarrollo");
        }
        finally { L.Set(Lang.Es); }
        ShortcutCatalog.FindAction(ShortcutIds.FileRename)!.Title.Should().Be("Cambiar nombre");
        ShortcutMap.Default.ChipFor("> apagar").Should().Be("Comandos");
        Categories.DisplayName("Desarrollo").Should().Be("Desarrollo");
    }
}
