using FluentAssertions;
using Microsoft.Data.Sqlite;
using ZeroStart.Core.Files;
using ZeroStart.Core.Search;
using ZeroStart.Core.Settings;
using ZeroStart.Core.Storage;

namespace ZeroStart.Core.Tests.Files;

/// <summary>F4c: files.db es descartable: si se corrompe se borra y se reindexa; un cambio de modo la recrea.</summary>
public sealed class FilesRecoveryTests : FilesTestBase
{
    private const int PageSize = 4096;
    private readonly List<string> _log = [];

    private FilesDatabase NewDb(TimeSpan? closeWait = null) =>
        Track(new FilesDatabase(DbPath, l => { lock (_log) _log.Add(l); }, closeWait));

    private FileIndexer NewIx(FilesDatabase db, FilesSettings? s = null) =>
        Track(new FileIndexer(db, s ?? Settings(), quietPeriod: TimeSpan.FromMilliseconds(150),
            lightRoots: () => [], driveRoots: () => []));

    private static long Count(FilesDatabase db, string sql)
    {
        using var c = db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        return Convert.ToInt64(cmd.ExecuteScalar());
    }

    /// <summary>files.db con filas de relleno (de un "pasado"), cerrada, para después dañarla.</summary>
    private void BuildBigIndex(int rows = 20_000)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(DbPath)!);
        using (var db = new Database(DbPath, Migrations.Files))
        using (var c = db.Open())
        {
            using var tx = c.BeginTransaction();
            for (int i = 0; i < rows; i++)
            {
                using var cmd = c.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText =
                    $"INSERT INTO files(path, name, dir, is_dir, size, mtime, root, gen) VALUES ('Z:\\old\\viejo_archivo_{i}.txt', 'viejo_archivo_{i}.txt', 'Z:\\old', 0, 1, 1, 'Z:\\old', 1)";
                cmd.ExecuteNonQuery();
            }
            tx.Commit();
            using var cp = c.CreateCommand();
            cp.CommandText = "PRAGMA wal_checkpoint(TRUNCATE)";
            cp.ExecuteNonQuery();
        }
        SqliteConnection.ClearAllPools();
        foreach (var f in new[] { DbPath + "-wal", DbPath + "-shm" })
            if (File.Exists(f)) File.Delete(f);
    }

    private void Garble(int first = 5, int stride = 2)
    {
        SqliteConnection.ClearAllPools();
        using var fs = new FileStream(DbPath, FileMode.Open, FileAccess.ReadWrite);
        long pages = fs.Length / PageSize;
        var junk = new byte[PageSize];
        Array.Fill(junk, (byte)0xFF);
        for (long p = first; p <= pages; p += stride)
        {
            fs.Seek((p - 1) * PageSize, SeekOrigin.Begin);
            fs.Write(junk);
        }
    }

    private void WriteNotADb() =>
        File.WriteAllBytes(DbPath, Enumerable.Range(0, 30_000).Select(i => (byte)(i * 7 + 3)).ToArray());

    private static Query Global(string text) => new(text, text);

    // ---------------------------------------------------------------- corrupción -> recrear y reindexar

    [Theory]
    [InlineData(false)] // páginas del FTS/tablas dañadas (SQLITE_CORRUPT)
    [InlineData(true)]  // archivo que ni siquiera es una base (SQLITE_NOTADB)
    public async Task CorruptFilesDb_IsRecreated_AndReindexed(bool notADb)
    {
        BuildBigIndex();
        if (notADb) WriteNotADb(); else Garble();
        string a = Touch("alpha.txt"), b = Touch(@"sub\beta.txt");
        var db = NewDb();
        var ix = NewIx(db);

        ix.Start();

        (await WaitFor(() => ix.Status.State == IndexerState.Idle && SafePaths(db).Contains(b))).Should().BeTrue();
        var paths = SafePaths(db);
        paths.Should().Contain(a).And.Contain(b);
        paths.Should().NotContain(p => p.StartsWith(@"Z:\old"), "las filas viejas se fueron con el archivo dañado");
        Count(db, "SELECT COUNT(*) FROM files_fts").Should().Be(paths.Count);
        new FileInfo(DbPath).Length.Should().BeLessThan(200_000);
        lock (_log) _log.Should().ContainSingle().Which.Should().Contain("corrupta");
        db.IsDisabled.Should().BeFalse();
    }

    private static List<string> SafePaths(FilesDatabase db)
    {
        try
        {
            using var c = db.Open();
            using var cmd = c.CreateCommand();
            cmd.CommandText = "SELECT path FROM files";
            using var r = cmd.ExecuteReader();
            var l = new List<string>();
            while (r.Read()) l.Add(r.GetString(0));
            return l;
        }
        catch (Exception ex) when (ex is IndexUnavailableException or SqliteException) { return []; }
    }

    [Fact]
    public async Task Search_ReturnsNothingWithoutThrowing_WhileFilesDbIsBeingRecreated()
    {
        BuildBigIndex(3000);
        Garble(first: 3, stride: 1);
        var db = NewDb();
        var provider = new FilesProvider(db, new FakeClipboard());

        // Primer intento: detecta la corrupción. Siguientes: índice no disponible. Nunca excepción.
        (await provider.QueryAsync(Global("viejo"), CancellationToken.None)).Should().BeEmpty();
        db.RecoveryPending.Should().BeTrue();
        (await provider.QueryAsync(Global("viejo"), CancellationToken.None)).Should().BeEmpty();
        (await provider.QueryAsync(new Query("/vi", "vi", SearchPrefixes.Files), CancellationToken.None)).Should().BeEmpty();
        lock (_log) _log.Should().ContainSingle("una sola línea de log por evento");

        db.Recover(RecoveryReason.Corruption).Should().BeTrue();
        db.RecoveryPending.Should().BeFalse();
        (await provider.QueryAsync(Global("viejo"), CancellationToken.None)).Should().BeEmpty();

        using (var c = db.Open())
        {
            using var cmd = c.CreateCommand();
            cmd.CommandText = @"INSERT INTO files(path, name, dir, is_dir, size, mtime, root) VALUES ('C:\x\nuevo_doc.txt', 'nuevo_doc.txt', 'C:\x', 0, 1, 1, 'C:\x')";
            cmd.ExecuteNonQuery();
        }
        (await provider.QueryAsync(Global("nuevo"), CancellationToken.None)).Should().ContainSingle();
    }

    [Fact]
    public async Task SecondCorruptionInTheSameSession_DisablesTheIndex_UntilReindex()
    {
        string a = Touch("one.txt");
        var db = NewDb();
        var ix = NewIx(db);
        var provider = new FilesProvider(db, new FakeClipboard());
        ix.Start();
        (await WaitFor(() => ix.Status.State == IndexerState.Idle && SafePaths(db).Contains(a))).Should().BeTrue();

        // Primera corrupción (con el índice ocioso): se recupera.
        WriteNotADb();
        await provider.QueryAsync(Global("one"), CancellationToken.None);
        string b = Touch("two.txt");
        (await WaitFor(() => ix.Status.State == IndexerState.Idle && SafePaths(db).Contains(b))).Should().BeTrue();
        db.IsDisabled.Should().BeFalse();

        // Segunda: se desactiva, sin bucles.
        WriteNotADb();
        (await provider.QueryAsync(Global("two"), CancellationToken.None)).Should().BeEmpty();
        db.IsDisabled.Should().BeTrue();
        (await WaitIdle(ix)).Should().BeTrue();
        (await provider.QueryAsync(Global("two"), CancellationToken.None)).Should().BeEmpty();
        lock (_log)
        {
            _log.Should().HaveCount(2);
            _log[1].Should().Contain("desactivado");
        }

        // "Reindexar" lo vuelve a intentar.
        ix.Rescan();
        (await WaitFor(() => !db.IsDisabled && ix.Status.State == IndexerState.Idle && SafePaths(db).Contains(b))).Should().BeTrue();
        (await provider.QueryAsync(Global("two"), CancellationToken.None)).Should().ContainSingle();
    }

    [Fact]
    public async Task Recover_WaitsForOpenConnections_BeforeDeleting()
    {
        var db = NewDb();
        var held = db.Open();
        using (var cmd = held.CreateCommand()) { cmd.CommandText = "INSERT INTO meta(key, value) VALUES ('k', 'v')"; cmd.ExecuteNonQuery(); }
        db.ReportCorruption(new SqliteException("x", 11));

        var recover = Task.Run(() => db.Recover(RecoveryReason.Corruption));
        await Task.Delay(400);
        recover.IsCompleted.Should().BeFalse("hay una conexión abierta");
        var open = () => db.Open();
        open.Should().Throw<IndexUnavailableException>("durante la recuperación no se abren conexiones nuevas");

        held.Dispose();
        (await recover.WaitAsync(TimeSpan.FromSeconds(10))).Should().BeTrue();
        Count(db, "SELECT COUNT(*) FROM meta").Should().Be(0, "la base es nueva");
    }

    [Fact]
    public async Task Recover_GivesUp_AndDisables_IfConnectionsNeverClose()
    {
        var db = NewDb(closeWait: TimeSpan.FromMilliseconds(250));
        using var held = db.Open();
        db.ReportCorruption(new SqliteException("x", 11));

        (await Task.Run(() => db.Recover(RecoveryReason.Corruption))).Should().BeFalse();
        db.IsDisabled.Should().BeTrue();
        File.Exists(DbPath).Should().BeTrue("no se borró nada con una conexión abierta");
    }

    [Fact]
    public async Task HoldOpen_AnchorIsReleased_AndReacquired_ByRecovery()
    {
        var db = NewDb();
        db.HoldOpen();
        db.ReportCorruption(new SqliteException("x", 11));

        (await Task.Run(() => db.Recover(RecoveryReason.Corruption))).Should().BeTrue();

        File.Exists(DbPath).Should().BeTrue();
        Count(db, "SELECT COUNT(*) FROM files").Should().Be(0);
    }

    // ---------------------------------------------------------------- cambio de modo

    private void PutMarker(FilesDatabase db)
    {
        using var c = db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "INSERT INTO meta(key, value) VALUES ('marker', '1')";
        cmd.ExecuteNonQuery();
    }

    private static bool HasMarker(FilesDatabase db) => Count(db, "SELECT COUNT(*) FROM meta WHERE key = 'marker'") == 1;

    [Fact]
    public async Task ModeChange_RecreatesFilesDb_ButAFolderChangeDoesNot()
    {
        string a = Touch("one.txt");
        string other = Path.Combine(Tmp, "other");
        Directory.CreateDirectory(other);
        File.WriteAllText(Path.Combine(other, "two.txt"), "x");
        var db = NewDb();
        var ix = NewIx(db, Settings() with { IndexMode = IndexModes.Light });
        ix.Start();
        (await WaitIdle(ix)).Should().BeTrue();
        PutMarker(db);

        // Mismo modo, otras carpetas: se conserva el archivo (se borran solo las filas de lo que ya no se indexa).
        ix.ApplySettings(Settings(Root, other) with { IndexMode = IndexModes.Light });
        (await WaitIdle(ix)).Should().BeTrue();
        HasMarker(db).Should().BeTrue();
        SafePaths(db).Should().Contain(Path.Combine(other, "two.txt"));

        // Otro modo: files.db nueva.
        ix.ApplySettings(Settings(Root, other) with { IndexMode = IndexModes.Full });
        (await WaitFor(() => ix.Status.State == IndexerState.Idle && !HasMarker(db))).Should().BeTrue();
        (await WaitIdle(ix)).Should().BeTrue();
        HasMarker(db).Should().BeFalse();
        SafePaths(db).Should().Contain(a).And.Contain(Path.Combine(other, "two.txt"));
        Count(db, "SELECT COUNT(*) FROM meta WHERE key = 'mode' AND value = 'full'").Should().Be(1);
        db.IsDisabled.Should().BeFalse();

        // "Incluir carpetas del sistema" también cambia lo que hay en el índice.
        PutMarker(db);
        ix.ApplySettings(Settings(Root, other) with { IndexMode = IndexModes.Full, IncludeSystemFolders = true });
        (await WaitFor(() => ix.Status.State == IndexerState.Idle && !HasMarker(db))).Should().BeTrue();
        (await WaitIdle(ix)).Should().BeTrue();
        Count(db, "SELECT COUNT(*) FROM meta WHERE key = 'mode' AND value = 'full+sys'").Should().Be(1);
    }

    [Fact]
    public async Task ModeChangedWhileClosed_RecreatesFilesDb_OnNextStart()
    {
        Touch("one.txt");
        var db = NewDb();
        var first = NewIx(db, Settings() with { IndexMode = IndexModes.Light });
        first.Start();
        (await WaitIdle(first)).Should().BeTrue();
        PutMarker(db);
        first.Dispose();

        var second = NewIx(db, Settings() with { IndexMode = IndexModes.Full });
        second.Start();
        (await WaitFor(() => second.Status.State == IndexerState.Idle && !HasMarker(db) && SafePaths(db).Count > 0)).Should().BeTrue();
        Count(db, "SELECT COUNT(*) FROM meta WHERE key = 'mode' AND value = 'full'").Should().Be(1);
    }

    [Fact]
    public async Task ModeChange_CancelsARunningScan_AndStillRecreates()
    {
        // Con la compuerta cerrada el escaneo queda bloqueado con la conexión abierta: el cambio de modo debe soltarla.
        for (int i = 0; i < 50; i++) Touch($"d{i}\\f{i}.txt");
        var gate = Track(new IndexerGate());
        gate.Pause(PauseReason.Other);
        var db = NewDb();
        var ix = Track(new FileIndexer(db, Settings() with { IndexMode = IndexModes.Light }, gate,
            quietPeriod: TimeSpan.FromMilliseconds(150), lightRoots: () => [], driveRoots: () => []));
        ix.Start();
        await Task.Delay(500);
        ix.Status.State.Should().Be(IndexerState.Paused);

        ix.ApplySettings(Settings() with { IndexMode = IndexModes.Full });
        gate.Resume(PauseReason.Other);

        (await WaitFor(() => ix.Status.State == IndexerState.Idle && SafePaths(db).Count >= 50)).Should().BeTrue();
        db.IsDisabled.Should().BeFalse();
        Count(db, "SELECT COUNT(*) FROM meta WHERE key = 'mode' AND value = 'full'").Should().Be(1);
    }
}
