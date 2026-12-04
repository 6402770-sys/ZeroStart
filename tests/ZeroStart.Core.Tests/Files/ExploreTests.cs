using FluentAssertions;
using ZeroStart.Core.Files;

namespace ZeroStart.Core.Tests.Files;

public sealed class ExplorePathTests
{
    private const string Profile = @"C:\Users\ana";
    private static string? Env(string name) => name.Equals("TEMP", StringComparison.OrdinalIgnoreCase) ? @"C:\Users\ana\AppData\Local\Temp\" : null;

    private static ExploreTarget? Parse(string text) =>
        ExplorePath.TryParse(text, out var t, Profile, Env) ? t : null;

    [Theory]
    [InlineData(@"C:\", @"C:\", "")]
    [InlineData(@"c:\Windows\", @"c:\Windows", "")]
    [InlineData(@"C:\Program Files (x86)\Steam\steamapps\", @"C:\Program Files (x86)\Steam\steamapps", "")]
    [InlineData(@"C:\Program Files (x86)\Steam\steamapps\com", @"C:\Program Files (x86)\Steam\steamapps", "com")]
    [InlineData(@"E:\juegos\ mi filtro ", @"E:\juegos", "mi filtro")]
    [InlineData(@"C:\a\..\b\", @"C:\b", "")]
    [InlineData(@"~\", @"C:\Users\ana", "")]
    [InlineData(@"~\Documents\inf", @"C:\Users\ana\Documents", "inf")]
    [InlineData(@"%TEMP%\", @"C:\Users\ana\AppData\Local\Temp", "")]
    [InlineData(@"%temp%\x", @"C:\Users\ana\AppData\Local\Temp", "x")]
    public void Valid(string text, string folder, string filter) =>
        Parse(text).Should().Be(new ExploreTarget(folder, filter));

    [Theory]
    [InlineData("")]
    [InlineData("steam")]
    [InlineData("C:")]
    [InlineData(@"C:algo\")]
    [InlineData(@"\\servidor\recurso\")]
    [InlineData(@"\Windows\")]
    [InlineData(@"carpeta\sub\")]
    [InlineData(@"~algo\")]
    [InlineData(@"%NOEXISTE%\")]
    [InlineData(@"%TEMP%x\")]
    [InlineData(@"C:\a|b\")]
    [InlineData(@"C:\a:b\")]
    [InlineData(@"C:\a*\")]
    public void Invalid(string text) => Parse(text).Should().BeNull();

    [Theory]
    [InlineData(@"C:\a\b\", @"C:\a\")]
    [InlineData(@"C:\a\", @"C:\")]
    [InlineData(@"~\Documents\", @"C:\Users\ana\")]
    public void ParentText_GoesUpOneFolder(string text, string parent) =>
        ExplorePath.ParentText(text, Profile, Env).Should().Be(parent);

    [Theory]
    [InlineData(@"C:\")]          // raíz de la unidad: Retroceso no sube
    [InlineData(@"C:\a\fil")]     // con filtro: borra texto
    [InlineData(@"C:\a")]         // sin barra final
    [InlineData("steam")]
    [InlineData("")]
    public void ParentText_NullWhereBackspaceDeletes(string text) =>
        ExplorePath.ParentText(text, Profile, Env).Should().BeNull();

    [Fact]
    public void TextFor_AndDisplayName()
    {
        ExplorePath.TextFor(@"C:\a").Should().Be(@"C:\a\");
        ExplorePath.TextFor(@"C:\").Should().Be(@"C:\");
        ExplorePath.DisplayName(@"C:\Program Files").Should().Be("Program Files");
        ExplorePath.DisplayName(@"C:\").Should().Be(@"C:\");
    }
}

public sealed class FolderListingTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "zs-explore-" + Guid.NewGuid().ToString("N"));

    public FolderListingTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        foreach (var f in Directory.EnumerateFileSystemEntries(_dir, "*", SearchOption.AllDirectories))
            File.SetAttributes(f, FileAttributes.Normal);
        Directory.Delete(_dir, recursive: true);
    }

    private void Files(params string[] names) { foreach (var n in names) File.WriteAllText(Path.Combine(_dir, n), "x"); }
    private void Dirs(params string[] names) { foreach (var n in names) Directory.CreateDirectory(Path.Combine(_dir, n)); }

    private static FolderEntry F(string name) => new(name, false, 0, default);
    private static FolderEntry D(string name) => new(name, true, 0, default);

    [Fact]
    public void NaturalCompare_NumbersByValue_CaseInsensitive()
    {
        var names = new List<string> { "archivo10", "Archivo2", "archivo1", "b", "a", "archivo02x" };
        names.Sort(FolderListing.NaturalCompare);
        names.Should().Equal("a", "archivo1", "Archivo2", "archivo02x", "archivo10", "b");
    }

    [Fact]
    public void Load_FoldersFirst_NaturalOrder_SkipsHiddenAndSystem()
    {
        Files("nota10.txt", "nota2.txt", "oculto.txt", "sistema.txt");
        Dirs("zeta", "Alfa", ".git");
        File.SetAttributes(Path.Combine(_dir, "oculto.txt"), FileAttributes.Hidden);
        File.SetAttributes(Path.Combine(_dir, "sistema.txt"), FileAttributes.System);
        File.SetAttributes(Path.Combine(_dir, ".git"), FileAttributes.Directory | FileAttributes.Hidden);

        var c = FolderListing.Load(_dir, CancellationToken.None);
        c.Error.Should().Be(FolderError.None);
        c.Entries.Select(e => e.Name).Should().Equal("Alfa", "zeta", "nota2.txt", "nota10.txt");
        c.Entries.Select(e => e.IsDir).Should().Equal(true, true, false, false);
        c.Total.Should().Be(4);
        c.Truncated.Should().BeFalse();
        c.PathOf(c.Entries[0]).Should().Be(Path.Combine(_dir, "Alfa"));
        FolderListing.EmptyMessage(c).Should().BeNull();
        FolderListing.Header(_dir, 4, c).Should().Be(Path.GetFileName(_dir) + " · 4 elementos");
    }

    [Fact]
    public void Load_RespectsTheCap_AndCountsEverything()
    {
        Files("1.txt", "2.txt", "3.txt", "4.txt", "5.txt");
        var c = FolderListing.Load(_dir, CancellationToken.None, maxEntries: 3);
        c.Entries.Should().HaveCount(3);
        c.Total.Should().Be(5);
        c.Truncated.Should().BeTrue();
        FolderListing.Header(_dir, 3, c).Should().Be(Path.GetFileName(_dir) + " · Mostrando 3 de 5…");
        FolderListing.MaxEntries.Should().Be(5000);
    }

    [Fact]
    public void Load_ErrorsAndEmpty()
    {
        var missing = FolderListing.Load(Path.Combine(_dir, "no"), CancellationToken.None);
        missing.Error.Should().Be(FolderError.NotFound);
        FolderListing.EmptyMessage(missing).Should().Be("La carpeta no existe.");

        FolderListing.EmptyMessage(FolderListing.Load(_dir, CancellationToken.None)).Should().Be("Carpeta vacía.");
        FolderListing.EmptyMessage(new FolderContents(_dir, [], 0, FolderError.AccessDenied))
            .Should().Be("No hay permiso para ver esta carpeta.");
    }

    [Fact]
    public void Load_Canceled_Throws()
    {
        Files("a.txt");
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var act = () => FolderListing.Load(_dir, cts.Token);
        act.Should().Throw<OperationCanceledException>();
    }

    [Fact]
    public void Filter_EmptyKeepsOrder_OtherwiseByScore()
    {
        var c = new FolderContents(@"C:\s", [D("common"), D("downloading"), F("config.vdf"), F("libraryfolders.vdf")], 4);
        FolderListing.Filter(c, "  ").Should().BeSameAs(c.Entries);
        var hits = FolderListing.Filter(c, "com");
        hits.Should().NotBeEmpty();
        hits[0].Name.Should().Be("common");
        hits.Select(e => e.Name).Should().NotContain("libraryfolders.vdf");
        FolderListing.Filter(c, "zzz").Should().BeEmpty();
        // Todas las palabras tienen que coincidir.
        FolderListing.Filter(c, "library vdf").Select(e => e.Name).Should().Equal("libraryfolders.vdf");
    }

    [Fact]
    public void Subtitle_AndSize()
    {
        var now = new DateTime(2026, 12, 4, 12, 0, 0, DateTimeKind.Utc);
        FolderListing.Subtitle(new FolderEntry("x", true, 0, now.AddDays(-3)), now).Should().Be("Carpeta · modificada hace 3 días");
        FolderListing.Subtitle(new FolderEntry("x", false, 1_258_291, now.AddHours(-2)), now).Should().Be("1,2 MB · modificado hace 2 h");
        FolderListing.FormatSize(512).Should().Be("512 B");
        FolderListing.FormatSize(348_160).Should().Be("340 KB");
    }
}
