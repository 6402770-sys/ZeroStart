using System.Diagnostics;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using ZeroStart.Core.Files;
using ZeroStart.Core.Search;

namespace ZeroStart.Core.Tests.Files;

public sealed class FilesProviderTests : FilesTestBase
{
    private readonly FakeClipboard _clip = new();
    private readonly List<ProcessStartInfo> _started = [];

    private FilesProvider Provider() => new(Db, _clip, psi => { lock (_started) _started.Add(psi); });

    private static Query Global(string text) => new(text, text);
    private static Query Prefixed(string text) => new("/" + text, text, SearchPrefixes.Files);

    private async Task<IReadOnlyList<SearchResult>> Run(Query q) => await Provider().QueryAsync(q, CancellationToken.None);

    private void Seed()
    {
        InsertRow(@"C:\Users\x\Documents\MyReport.docx");
        InsertRow(@"C:\Users\x\Documents\report_final.pdf");
        InsertRow(@"C:\Users\x\Documents\Reporte anual 2024.xlsx");
        InsertRow(@"C:\Users\x\Pictures\photo.jpg");
        InsertRow(@"C:\Users\x\Pictures\Camión de bomberos.png");
        InsertRow(@"C:\Users\x\Documents\50%_off.txt");
    }

    [Fact]
    public void Metadata_MatchesContract()
    {
        var p = Provider();
        p.Id.Should().Be("files");
        p.Prefixes.Should().Equal("/");
        p.ParticipatesInGlobalSearch.Should().BeTrue();
        p.Weight.Should().Be(0.8);
        p.MaxResults.Should().Be(6);
        p.IsFallback.Should().BeFalse();
        FilesProvider.PrefixedResults.Should().Be(30);
    }

    [Fact]
    public async Task Substring_FindsInsideName_CaseInsensitive()
    {
        Seed();
        var r = await Run(Global("port"));
        r.Select(x => x.Title).Should().Contain(["MyReport.docx", "report_final.pdf", "Reporte anual 2024.xlsx"]);
        r.Should().NotContain(x => x.Title == "photo.jpg");

        (await Run(Global("PORT"))).Select(x => x.Title).Should().Contain("MyReport.docx");
    }

    [Fact]
    public async Task Ranking_PrefixBeatsInnerSubstring()
    {
        Seed();
        var r = await Run(Global("report"));
        r[0].Title.Should().BeOneOf("report_final.pdf", "Reporte anual 2024.xlsx");
        r.Select(x => x.Title).Should().Contain("MyReport.docx");
        r.Select(x => x.Score).Should().BeInDescendingOrder();
        r.Should().OnlyContain(x => x.Score > 0 && x.Score <= 1);
    }

    [Fact]
    public async Task WithoutPrefix_NeedsAtLeastThreeChars()
    {
        Seed();
        (await Run(Global("re"))).Should().BeEmpty();
        (await Run(Global("rep"))).Should().NotBeEmpty();
    }

    [Fact]
    public async Task WithPrefix_ShortQueriesUseNamePrefixFallback()
    {
        Seed();
        var one = await Run(Prefixed("r"));
        one.Select(x => x.Title).Should().BeEquivalentTo(["report_final.pdf", "Reporte anual 2024.xlsx"]);
        var two = await Run(Prefixed("my"));
        two.Select(x => x.Title).Should().Equal("MyReport.docx");
        (await Run(Prefixed("5"))).Select(x => x.Title).Should().Equal("50%_off.txt");
        (await Run(Prefixed("%"))).Should().BeEmpty("el % es literal, no comodín");
    }

    [Fact]
    public async Task EmptyText_ReturnsNothing()
    {
        Seed();
        (await Run(Prefixed(""))).Should().BeEmpty();
        (await Run(Global("  "))).Should().BeEmpty();
    }

    [Fact]
    public async Task Diacritics_AreIgnored()
    {
        Seed();
        (await Run(Global("camion"))).Select(x => x.Title).Should().Equal("Camión de bomberos.png");
        (await Run(Global("camión"))).Select(x => x.Title).Should().Equal("Camión de bomberos.png");
    }

    [Fact]
    public async Task MultipleTokens_AreAnded_InAnyOrder()
    {
        Seed();
        (await Run(Global("anual reporte"))).Select(x => x.Title).Should().Equal("Reporte anual 2024.xlsx");
        (await Run(Global("report xlsx"))).Select(x => x.Title).Should().Equal("Reporte anual 2024.xlsx");
        // token corto + largo: el corto filtra en memoria
        (await Run(Global("report 20"))).Select(x => x.Title).Should().Equal("Reporte anual 2024.xlsx");
    }

    [Fact]
    public async Task SpecialCharacters_DoNotBreakFts()
    {
        Seed();
        foreach (var s in new[] { "\"report", "rep\"ort", "report*", "a OR b", "NEAR(a b)", "col:umn", "'", "%%%", "-report", "(report)" })
        {
            var act = async () => await Run(Global(s));
            await act.Should().NotThrowAsync();
        }
        (await Run(Global("\"report\""))).Should().BeEmpty(); // las comillas son literales: ningún nombre las tiene
    }

    [Fact]
    public async Task Limits_GlobalSix_PrefixThirty()
    {
        for (int i = 0; i < 60; i++) InsertRow($@"C:\d\invoice_{i:D2}.pdf");
        (await Run(Global("invoice"))).Should().HaveCount(6);
        (await Run(Prefixed("invoice"))).Should().HaveCount(30);
    }

    [Fact]
    public async Task ShallowAndRecent_BreakTies()
    {
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        InsertRow(@"C:\a\b\c\d\e\f\g\h\budget.xlsx", mtime: now - 400L * 86400);
        InsertRow(@"C:\x\budget.xlsx", mtime: now - 400L * 86400);
        var r = await Run(Global("budget"));
        r[0].Id.Should().Be(@"file:C:\x\budget.xlsx", "igual nombre: el más superficial primero");

        InsertRow(@"C:\p\invoice.pdf", mtime: now - 400L * 86400);
        InsertRow(@"C:\q\invoice.pdf", mtime: now - 3L * 86400);
        (await Run(Global("invoice")))[0].Id.Should().Be(@"file:C:\q\invoice.pdf", "igual nombre y profundidad: el más reciente primero");
    }

    [Fact]
    public async Task Result_Shape_TitleSubtitleIdIconActions()
    {
        string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string inProfile = Path.Combine(profile, "Documents", "unique_zeta_file.txt");
        InsertRow(inProfile);
        InsertRow(@"D:\data\unique_zeta_other.txt");

        var r = await Run(Global("unique_zeta"));
        var mine = r.Single(x => x.Id == "file:" + inProfile);
        mine.Title.Should().Be("unique_zeta_file.txt");
        mine.Subtitle.Should().Be(@"~\Documents");
        mine.Section.Should().Be("Archivos");
        mine.Icon.Should().Be(IconRef.FromPath(inProfile));
        r.Single(x => x.Id.StartsWith("file:D:")).Subtitle.Should().Be(@"D:\data");

        // Sin acciones nativas (IShellItemActions): las que no las necesitan, en el orden del menú de Windows.
        mine.Actions.Select(a => a.Title).Should().Equal("Abrir", "Abrir con…", "Abrir ubicación del archivo", "Editar en el Bloc de notas",
            "Copiar como ruta de acceso", "Cambiar nombre");
        mine.Actions[0].Shortcut.Should().Be(new Shortcut(false, false, false, "Enter"));
        mine.Actions.Single(a => a.Title == "Abrir ubicación del archivo").Shortcut.Should().Be(new Shortcut(true, false, false, "O"));
        mine.Actions.Single(a => a.Title == "Copiar como ruta de acceso").Shortcut.Should().Be(new Shortcut(true, true, false, "C"));
    }

    [Fact]
    public async Task Actions_LaunchTheRightProcesses_AndCopyPath()
    {
        string path = @"C:\Users\x\My Docs\report one.docx";
        InsertRow(path);
        var res = (await Run(Global("report one")))[0];

        foreach (var title in new[] { "Abrir", "Abrir ubicación del archivo", "Abrir con…", "Copiar como ruta de acceso" })
            await res.Actions.Single(a => a.Title == title).Execute(new ActionContext());

        _started.Should().HaveCount(3);
        _started[0].FileName.Should().Be(path);
        _started[0].UseShellExecute.Should().BeTrue();
        _started[1].FileName.Should().Be("explorer.exe");
        _started[1].Arguments.Should().Be($"/select,\"{path}\"");
        _started[2].FileName.Should().Be("rundll32.exe");
        _started[2].Arguments.Should().Be($"shell32.dll,OpenAs_RunDLL \"{path}\"");
        _clip.Texts.Should().Equal(path);
    }

    [Fact]
    public async Task Cancelled_ReturnsEmpty()
    {
        Seed();
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        (await Provider().QueryAsync(Global("report"), cts.Token)).Should().BeEmpty();
    }

    [Fact]
    public async Task EndToEnd_IndexerThenProvider()
    {
        Touch(@"docs\MyReport.docx");
        Touch(@"docs\readme.md");
        var ix = NewIndexer();
        ix.Start();
        (await WaitIdle(ix)).Should().BeTrue();

        var r = await Run(Global("port"));
        r.Should().ContainSingle().Which.Title.Should().Be("MyReport.docx");
        r[0].Id.Should().Be("file:" + Path.Combine(Root, @"docs\MyReport.docx"));
    }

    [Fact]
    public void Migration_TrigramFts_Works_AndTriggersKeepItInSync()
    {
        using var c = Db.Open();
        long Count(string sql)
        {
            using var cmd = c.CreateCommand();
            cmd.CommandText = sql;
            return Convert.ToInt64(cmd.ExecuteScalar());
        }
        void Exec(string sql)
        {
            using var cmd = c.CreateCommand();
            cmd.CommandText = sql;
            cmd.ExecuteNonQuery();
        }

        using (var v = c.CreateCommand())
        {
            v.CommandText = "SELECT sqlite_version()";
            var parts = ((string)v.ExecuteScalar()!).Split('.');
            (int.Parse(parts[0]) * 100 + int.Parse(parts[1])).Should().BeGreaterThanOrEqualTo(345); // >= 3.45
        }

        Exec("INSERT INTO files(path,name,dir,is_dir,root) VALUES ('C:\\a\\MyReport.docx','MyReport.docx','C:\\a',0,'C:\\')");
        Count("SELECT COUNT(*) FROM files_fts WHERE files_fts MATCH '\"port\"'").Should().Be(1);
        Count("SELECT COUNT(*) FROM files_fts WHERE files_fts MATCH '\"PORT\"'").Should().Be(1);
        Count("SELECT COUNT(*) FROM files_fts WHERE files_fts MATCH '\"xyz\"'").Should().Be(0);

        // UPDATE que cambia el nombre re-indexa; uno que no lo cambia no rompe nada.
        Exec("UPDATE files SET size = 5");
        Exec("UPDATE files SET name = 'Budget.xlsx'");
        Count("SELECT COUNT(*) FROM files_fts WHERE files_fts MATCH '\"port\"'").Should().Be(0);
        Count("SELECT COUNT(*) FROM files_fts WHERE files_fts MATCH '\"dget\"'").Should().Be(1);

        Exec("DELETE FROM files");
        Count("SELECT COUNT(*) FROM files_fts WHERE files_fts MATCH '\"dget\"'").Should().Be(0);
        Count("SELECT COUNT(*) FROM files_fts WHERE files_fts MATCH '\"dget\"'").Should().Be(0);
        Exec("INSERT INTO files_fts(files_fts) VALUES ('integrity-check')"); // lanza si el índice quedó inconsistente
    }

    [Fact]
    public void Migration_PathIsUniqueCaseInsensitive()
    {
        InsertRow(@"C:\a\File.txt");
        var act = () => InsertRow(@"C:\A\FILE.TXT");
        act.Should().Throw<SqliteException>();
    }
}
