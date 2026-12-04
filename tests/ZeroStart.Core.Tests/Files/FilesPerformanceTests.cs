using System.Diagnostics;
using FluentAssertions;
using ZeroStart.Core.Files;
using ZeroStart.Core.Search;
using ZeroStart.Core.Settings;
using Xunit.Abstractions;

namespace ZeroStart.Core.Tests.Files;

/// <summary>Mide tiempos: corre sola, después de los tests en paralelo, para que la carga de los demás no la vuelva inestable.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class PerformanceCollection
{
    public const string Name = "Medición de rendimiento";
}

[Collection(PerformanceCollection.Name)]
public sealed class FilesPerformanceTests(ITestOutputHelper output) : FilesTestBase
{
    private static readonly string[] Words =
    [
        "report", "invoice", "budget", "photo", "holiday", "project", "notes", "meeting", "summary", "design", "backup",
        "archive", "draft", "final", "readme", "config", "setup", "install", "driver", "music", "video", "scan",
        "contract", "resume", "letter", "plan", "sketch", "data", "export", "import", "screenshot", "IMG", "DSC",
    ];
    private static readonly string[] Exts = [".docx", ".pdf", ".xlsx", ".jpg", ".png", ".txt", ".md", ".zip", ".mp4", ".cs"];

    private void BulkInsert(int rows)
    {
        var rnd = new Random(42);
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        using var c = Db.Open();
        using var tx = c.BeginTransaction();
        using var cmd = c.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "INSERT INTO files(path,name,dir,is_dir,size,mtime,root) VALUES ($p,$n,$d,0,$s,$m,'C:\\Users\\bench')";
        var p = cmd.Parameters.Add("$p", Microsoft.Data.Sqlite.SqliteType.Text);
        var n = cmd.Parameters.Add("$n", Microsoft.Data.Sqlite.SqliteType.Text);
        var d = cmd.Parameters.Add("$d", Microsoft.Data.Sqlite.SqliteType.Text);
        var s = cmd.Parameters.Add("$s", Microsoft.Data.Sqlite.SqliteType.Integer);
        var m = cmd.Parameters.Add("$m", Microsoft.Data.Sqlite.SqliteType.Integer);
        cmd.Prepare();
        for (int i = 0; i < rows; i++)
        {
            string name = $"{Words[rnd.Next(Words.Length)]}_{Words[rnd.Next(Words.Length)]}{rnd.Next(10000)}{Exts[rnd.Next(Exts.Length)]}";
            string dir = $@"C:\Users\bench\{Words[rnd.Next(Words.Length)]}{rnd.Next(300)}\{Words[rnd.Next(Words.Length)]}{rnd.Next(50)}";
            p.Value = dir + "\\" + name + "#" + i; // único
            n.Value = name;
            d.Value = dir;
            s.Value = rnd.Next(1_000_000);
            m.Value = now - rnd.Next(0, 3 * 365 * 86400);
            cmd.ExecuteNonQuery();
        }
        tx.Commit();
    }

    [Fact]
    public async Task Query_On200kRows_IsFast()
    {
        var sw = Stopwatch.StartNew();
        BulkInsert(200_000);
        output.WriteLine($"insert 200k rows (con triggers FTS): {sw.ElapsedMilliseconds} ms; db {new FileInfo(DbPath).Length / 1024 / 1024} MB");

        // Costo de abrir una conexión corta (decide si el provider necesita una conexión retenida).
        using (Db.Open()) { }
        sw.Restart();
        for (int i = 0; i < 50; i++) using (Db.Open()) { }
        double openMs = sw.Elapsed.TotalMilliseconds / 50;
        output.WriteLine($"Database.Open(): {openMs:F2} ms promedio");
        openMs.Should().BeLessThan(10);

        var provider = new FilesProvider(Db, new FakeClipboard());
        var queries = new (string Label, Query Q)[]
        {
            ("selectiva 'holiday_inv'", new Query("holiday_inv", "holiday_inv")),
            ("media 'report'", new Query("report", "report")),
            ("común 'doc' (decenas de miles de matches)", new Query("doc", "doc")),
            ("sufijo '.pdf'", new Query(".pdf", ".pdf")),
            ("dos tokens 'budget pdf'", new Query("budget pdf", "budget pdf")),
            ("prefijo '/r' (LIKE)", new Query("/r", "r", SearchPrefixes.Files)),
            ("prefijo '/qz' (LIKE sin matches: recorre todo)", new Query("/qz", "qz", SearchPrefixes.Files)),
            ("sin matches 'zzzq'", new Query("zzzq", "zzzq")),
        };

        double worstMedian = 0;
        foreach (var (label, q) in queries)
        {
            for (int i = 0; i < 3; i++) await provider.QueryAsync(q, CancellationToken.None); // calentar
            var times = new List<double>();
            int count = 0;
            for (int i = 0; i < 25; i++)
            {
                sw.Restart();
                var r = await provider.QueryAsync(q, CancellationToken.None);
                times.Add(sw.Elapsed.TotalMilliseconds);
                count = r.Count;
            }
            times.Sort();
            double median = times[times.Count / 2];
            worstMedian = Math.Max(worstMedian, median);
            output.WriteLine($"{label}: mediana {median:F1} ms, p95 {times[(int)(times.Count * 0.95)]:F1} ms, max {times[^1]:F1} ms, {count} resultados");
        }
        worstMedian.Should().BeLessThan(50, "objetivo del spec: < 50 ms sobre 200k filas (meta < 15 ms)");
    }

    /// <summary>
    /// Medición manual sobre el %USERPROFILE% real, con una base TEMPORAL (no toca AppData\ZeroStart).
    /// Se ejecuta solo con ZS_REAL_SCAN=1.
    /// </summary>
    [Fact]
    public async Task RealScan_OfUserProfile_Measurements()
    {
        if (Environment.GetEnvironmentVariable("ZS_REAL_SCAN") != "1") return;

        var logs = new List<string>();
        var ix = Track(new FileIndexer(Db, new FilesSettings(), log: logs.Add));
        var before = Process.GetCurrentProcess();
        long baseline = before.PrivateMemorySize64;
        var sw = Stopwatch.StartNew();
        ix.Start();
        (await WaitIdle(ix, 30 * 60_000)).Should().BeTrue();
        sw.Stop();

        var proc = Process.GetCurrentProcess();
        long files = Scalar("SELECT COUNT(*) FROM files WHERE is_dir = 0");
        long dirs = Scalar("SELECT COUNT(*) FROM files WHERE is_dir = 1");
        long dbBytes = new FileInfo(DbPath).Length;
        string wal = DbPath + "-wal";
        if (File.Exists(wal)) dbBytes += new FileInfo(wal).Length;
        output.WriteLine($"REAL SCAN {Environment.GetEnvironmentVariable("USERPROFILE")}: {files} archivos + {dirs} carpetas en {sw.Elapsed.TotalSeconds:F1} s");
        output.WriteLine($"DB: {dbBytes / 1024.0 / 1024:F1} MB (incluye WAL); filas reportadas por Status: {ix.Status.IndexedCount}");
        output.WriteLine($"Proceso de test: private actual {proc.PrivateMemorySize64 / 1024 / 1024} MB (antes {baseline / 1024 / 1024} MB), pico paged/commit {proc.PeakPagedMemorySize64 / 1024 / 1024} MB, pico working set {proc.PeakWorkingSet64 / 1024 / 1024} MB");
        foreach (var l in logs) output.WriteLine("LOG: " + l);

        var provider = new FilesProvider(Db, new FakeClipboard());
        foreach (var term in new[] { "readme", "config", "docx", "setup" })
        {
            var q = new Query(term, term);
            await provider.QueryAsync(q, CancellationToken.None);
            sw.Restart();
            var r = await provider.QueryAsync(q, CancellationToken.None);
            output.WriteLine($"query '{term}': {sw.Elapsed.TotalMilliseconds:F1} ms, top: {r.FirstOrDefault()?.Id}");
        }
    }
}
