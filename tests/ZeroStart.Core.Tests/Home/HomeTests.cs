using FluentAssertions;
using ZeroStart.Core.Apps;
using ZeroStart.Core.Home;
using ZeroStart.Core.Search;

namespace ZeroStart.Core.Tests.Home;

public sealed class GreetingTests
{
    [Theory]
    [InlineData(0, "Buenas noches")]
    [InlineData(4, "Buenas noches")]
    [InlineData(5, "Buenos días")]
    [InlineData(11, "Buenos días")]
    [InlineData(12, "Buenas tardes")]
    [InlineData(19, "Buenas tardes")]
    [InlineData(20, "Buenas noches")]
    [InlineData(23, "Buenas noches")]
    public void ForHour_Boundaries(int hour, string expected) => Greeting.ForHour(hour).Should().Be(expected);

    [Theory]
    [InlineData("Juan Pérez", "Juan")]
    [InlineData("  María   Sol ", "María")]
    [InlineData("Ana", "Ana")]
    [InlineData("", "")]
    [InlineData(null, "")]
    [InlineData("64027", "")]
    public void FirstName(string? input, string expected) => Greeting.FirstName(input).Should().Be(expected);

    [Fact]
    public void Compose_WithAndWithoutName()
    {
        var morning = new DateTime(2026, 12, 3, 9, 0, 0);
        Greeting.Compose(morning, "Juan Pérez").Should().Be("Buenos días, Juan");
        Greeting.Compose(morning, "64027").Should().Be("Buenos días");
        Greeting.Compose(new DateTime(2026, 12, 3, 15, 42, 0), "Ana").Should().Be("Buenas tardes, Ana");
    }

    [Fact]
    public void DateText_EsAr()
    {
        // 3 de diciembre de 2026 es jueves.
        Greeting.DateText(new DateTime(2026, 12, 3, 15, 42, 0)).Should().Be("jueves 3 de diciembre · 15:42");
        Greeting.DateText(new DateTime(2026, 12, 2, 9, 5, 0)).Should().Be("miércoles 2 de diciembre · 09:05");
    }

    [Theory]
    [InlineData(0, 0, 60000)]
    [InlineData(30, 0, 30000)]
    [InlineData(59, 999, 1)]
    [InlineData(10, 250, 49750)]
    public void MillisecondsToNextMinute(int sec, int ms, int expected) =>
        Greeting.MillisecondsToNextMinute(new DateTime(2026, 1, 1, 10, 0, sec, ms)).Should().Be(expected);
}

public sealed class RecentsMixerTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);
    private static RecentCandidate App(string id, int minutesAgo) => new(RecentKind.App, id, id, T0.AddMinutes(-minutesAgo));
    private static RecentCandidate File(string path, int minutesAgo) => new(RecentKind.File, path, path, T0.AddMinutes(-minutesAgo));

    [Fact]
    public void Mix_OrdersByDate_AcrossKinds_AndCaps()
    {
        var r = RecentsMixer.Mix([App("a", 10), App("b", 50)], [File("x", 5), File("y", 30), File("z", 90)], 4);
        r.Select(c => c.Key).Should().Equal("x", "a", "y", "b");
    }

    [Fact]
    public void Mix_TieGoesToApps_AndIsStable()
    {
        var r = RecentsMixer.Mix([App("a", 10), App("b", 10)], [File("x", 10)], 5);
        r.Select(c => c.Key).Should().Equal("a", "b", "x");
    }

    [Fact]
    public void Mix_DedupesSameKey_KeepingNewest()
    {
        var r = RecentsMixer.Mix([App("a", 10), App("a", 2)], [], 5);
        r.Should().ContainSingle().Which.At.Should().Be(T0.AddMinutes(-2));
    }

    [Fact]
    public void Mix_SameKeyDifferentKind_AreDistinct()
    {
        RecentsMixer.Mix([App("k", 1)], [File("k", 2)], 5).Should().HaveCount(2);
    }

    [Fact]
    public void Mix_Empty_And_ZeroMax()
    {
        RecentsMixer.Mix([], [], 5).Should().BeEmpty();
        RecentsMixer.Mix([App("a", 1)], [], 0).Should().BeEmpty();
    }

    [Fact]
    public void Mix_OnlyFiles_OrOnlyApps()
    {
        RecentsMixer.Mix([], [File("x", 1), File("y", 2)], 5).Select(c => c.Key).Should().Equal("x", "y");
        RecentsMixer.Mix([App("a", 1)], [], 5).Should().ContainSingle();
    }
}

public sealed class SuggestionsTests
{
    private static AppEntry A(string name) =>
        new("app:" + name, name, "Otros", IconRef.None, PreparedText.Create(name));

    private static readonly AppEntry[] Catalog =
    [
        A("7-Zip"), A("Bloc de notas"), A("Configuración"), A("Explorador de archivos"), A("Google Chrome"),
        A("Microsoft Edge"), A("Terminal"), A("Zoom"), A("Spotify"), A("Steam"),
    ];

    [Fact]
    public void WithoutFrecency_UsesCommonApps_InOrder()
    {
        var r = Suggestions.Pick(Catalog, _ => 0, []);
        r.Select(a => a.Name).Should().Equal("Explorador de archivos", "Microsoft Edge", "Terminal", "Configuración", "Bloc de notas");
    }

    [Fact]
    public void WithoutFrecency_DefaultBrowserReplacesEdge()
    {
        var r = Suggestions.Pick(Catalog, _ => 0, Suggestions.BrowserNamesFor("ChromeHTML"));
        r[1].Name.Should().Be("Google Chrome");
    }

    [Fact]
    public void WithoutFrecency_MissingCommonAppsAreSkipped()
    {
        var small = new[] { A("Terminal"), A("Zoom") };
        Suggestions.Pick(small, _ => 0, []).Select(a => a.Name).Should().Equal("Terminal");
    }

    [Fact]
    public void WithFrecency_TopFiveByScore_NoCommonFiller()
    {
        var scores = new Dictionary<string, double>
        {
            ["app:Spotify"] = 0.9, ["app:Steam"] = 0.8, ["app:Zoom"] = 0.7, ["app:7-Zip"] = 0.6, ["app:Google Chrome"] = 0.5, ["app:Terminal"] = 0.1,
        };
        var r = Suggestions.Pick(Catalog, id => scores.GetValueOrDefault(id), []);
        r.Select(a => a.Name).Should().Equal("Spotify", "Steam", "Zoom", "7-Zip", "Google Chrome");
    }

    [Fact]
    public void FewFrecencyApps_AreCompletedWithCommonOnes_WithoutRepeats()
    {
        var scores = new Dictionary<string, double> { ["app:Terminal"] = 0.9, ["app:Spotify"] = 0.4 };
        var r = Suggestions.Pick(Catalog, id => scores.GetValueOrDefault(id), []);
        r.Select(a => a.Name).Should().Equal("Terminal", "Spotify", "Explorador de archivos", "Microsoft Edge", "Configuración");
        r.Select(a => a.Id).Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void FrecencyTie_BreaksByName()
    {
        var r = Suggestions.Pick(Catalog, id => id is "app:Zoom" or "app:Steam" ? 1.0 : 0, []);
        r.Take(2).Select(a => a.Name).Should().Equal("Steam", "Zoom");
    }

    [Theory]
    [InlineData("ChromeHTML", "Google Chrome")]
    [InlineData("MSEdgeHTM", "Microsoft Edge")]
    [InlineData("FirefoxURL-308046B0AF4A39CB", "Firefox")]
    [InlineData("BraveHTML", "Brave")]
    public void BrowserNamesFor_KnownProgIds(string progId, string first) =>
        Suggestions.BrowserNamesFor(progId)[0].Should().Be(first);

    [Fact]
    public void BrowserNamesFor_Unknown_IsEmpty()
    {
        Suggestions.BrowserNamesFor(null).Should().BeEmpty();
        Suggestions.BrowserNamesFor("SomethingElse").Should().BeEmpty();
    }
}

public sealed class RecentFilesReaderTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "zs-recent-" + Guid.NewGuid().ToString("N"));

    public RecentFilesReaderTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    private string Lnk(string name, int minutesAgo, bool directory = false, bool validHeader = true)
    {
        var bytes = new byte[76];
        if (validHeader) BitConverter.GetBytes(0x4Cu).CopyTo(bytes, 0);
        BitConverter.GetBytes(directory ? 0x10u : 0x20u).CopyTo(bytes, 24);
        string p = Path.Combine(_dir, name + ".lnk");
        File.WriteAllBytes(p, bytes);
        File.SetLastWriteTimeUtc(p, DateTime.UtcNow.AddMinutes(-minutesAgo));
        return p;
    }

    [Fact]
    public void Refresh_OrdersByDate_StripsLnk_ExcludesFoldersAndBrokenHeaders()
    {
        Lnk("informe.pdf", 30);
        Lnk("Descargas", 5, directory: true);
        Lnk("foto.png", 10);
        Lnk("roto.txt", 1, validHeader: false);
        File.WriteAllText(Path.Combine(_dir, "ignorado.txt"), "x");
        var reader = new RecentFilesReader(_dir);
        reader.Snapshot.Should().BeNull();
        reader.Refresh().Should().BeTrue();
        reader.Snapshot!.Select(f => f.Name).Should().Equal("foto.png", "informe.pdf");
        reader.Snapshot[0].LnkPath.Should().EndWith("foto.png.lnk");
    }

    [Fact]
    public void Refresh_OnlyRereadsWhenFolderChanged()
    {
        Lnk("a.txt", 10);
        var reader = new RecentFilesReader(_dir);
        reader.Refresh().Should().BeTrue();
        var first = reader.Snapshot;
        reader.Refresh().Should().BeFalse();
        reader.Snapshot.Should().BeSameAs(first);

        Lnk("b.txt", 1);
        Directory.SetLastWriteTimeUtc(_dir, DateTime.UtcNow.AddMinutes(1));
        reader.Refresh().Should().BeTrue();
        reader.Snapshot!.Select(f => f.Name).Should().Equal("b.txt", "a.txt");
    }

    [Fact]
    public void Refresh_RespectsMax()
    {
        for (int i = 0; i < 8; i++) Lnk("f" + i, i + 1);
        var reader = new RecentFilesReader(_dir, max: 3);
        reader.Refresh();
        reader.Snapshot!.Select(f => f.Name).Should().Equal("f0", "f1", "f2");
    }

    [Fact]
    public void MissingFolder_GivesEmptySnapshot()
    {
        var reader = new RecentFilesReader(Path.Combine(_dir, "nope"));
        reader.Refresh().Should().BeTrue();
        reader.Snapshot.Should().BeEmpty();
        reader.Refresh().Should().BeFalse();
    }
}
