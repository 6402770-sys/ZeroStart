using System.Buffers.Binary;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using ZeroStart.Core.Storage;

namespace ZeroStart.Core.Tests.Storage;

/// <summary>F4c: migración de zerostart.db (quita las tablas de archivos), rescate si está corrupta y barrera de apertura.</summary>
public sealed class UserDatabaseMaintenanceTests : IDisposable
{
    private const int PageSize = 4096;
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "zs-maint-" + Guid.NewGuid().ToString("N"));
    private string DbPath => Path.Combine(_dir, "zerostart.db");
    private readonly List<string> _log = [];

    public UserDatabaseMaintenanceTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        for (int i = 0; i < 5; i++)
        {
            try { Directory.Delete(_dir, true); break; } catch { Thread.Sleep(100); }
        }
    }

    // ---------------------------------------------------------------- helpers

    private static SqliteConnection Raw(string path, SqliteOpenMode mode = SqliteOpenMode.ReadWriteCreate)
    {
        var c = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Mode = mode, Pooling = false }.ToString());
        c.Open();
        return c;
    }

    private static void Exec(SqliteConnection c, string sql)
    {
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    private static long Scalar(string path, string sql)
    {
        using var c = Raw(path, SqliteOpenMode.ReadOnly);
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        return Convert.ToInt64(cmd.ExecuteScalar());
    }

    private static string Text(string path, string sql)
    {
        using var c = Raw(path, SqliteOpenMode.ReadOnly);
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        return Convert.ToString(cmd.ExecuteScalar()) ?? "";
    }

    /// <summary>Base con el esquema de antes de F4c (migraciones 1 a 3), datos del usuario y un índice de archivos grande.</summary>
    private void BuildLegacy(int launches = 16, int clipboard = 12, int fileRows = 30_000)
    {
        var old = Migrations.All.Where(m => m.Version <= 3).ToList();
        using (var db = new Database(DbPath, old))
        using (var c = db.Open())
        {
            using var tx = c.BeginTransaction();
            for (int i = 0; i < launches; i++)
                Exec(c, $"INSERT INTO launches(item_id, ts) VALUES ('app:item{i}', {1_700_000_000 + i})");
            for (int i = 0; i < clipboard; i++)
                Exec(c, $"INSERT INTO clipboard(kind, text, hash, created, last_used, pinned) VALUES (0, 'texto {i}', 'h{i}', {i}, {i}, {i % 2})");
            Exec(c, "INSERT INTO meta(key, value) VALUES ('signature', 'x'), ('gen', '3')");
            for (int i = 0; i < fileRows; i++)
                Exec(c, $"INSERT INTO files(path, name, dir, is_dir, size, mtime, root, gen) VALUES ('C:\\data\\carpeta{i % 50}\\archivo_numero_{i}.txt', 'archivo_numero_{i}.txt', 'C:\\data\\carpeta{i % 50}', 0, {i}, {i}, 'C:\\data', 1)");
            tx.Commit();
            Exec(c, "PRAGMA wal_checkpoint(TRUNCATE)");
        }
        SqliteConnection.ClearAllPools();
        File.Delete(DbPath + "-wal");
        File.Delete(DbPath + "-shm");
    }

    /// <summary>Pisa con 0xFF las páginas (1-based) desde <paramref name="first"/>, una de cada <paramref name="stride"/>.</summary>
    private void Garble(int first, int stride)
    {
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

    private static bool QuickCheckOk(string path)
    {
        using var c = Raw(path, SqliteOpenMode.ReadOnly);
        using var cmd = c.CreateCommand();
        cmd.CommandText = "PRAGMA quick_check";
        return (string)cmd.ExecuteScalar()! == "ok";
    }

    private string[] CorruptCopies() =>
        Directory.GetFiles(_dir, "zerostart.corrupt-*.db").Order(StringComparer.Ordinal).ToArray();

    private void AssertUserData(int launches, int clipboard)
    {
        Scalar(DbPath, "SELECT COUNT(*) FROM launches").Should().Be(launches);
        Scalar(DbPath, "SELECT COUNT(*) FROM clipboard").Should().Be(clipboard);
        Scalar(DbPath, "SELECT COUNT(*) FROM sqlite_master WHERE name LIKE 'files%'").Should().Be(0);
    }

    // ---------------------------------------------------------------- migración

    [Fact]
    public void LegacyDb_DropsFileTables_KeepsUserData_AndShrinks()
    {
        BuildLegacy();
        long before = new FileInfo(DbPath).Length;
        before.Should().BeGreaterThan(1_000_000);

        var outcome = UserDatabaseMaintenance.Run(DbPath, _log.Add);

        outcome.Should().Be(MaintenanceOutcome.Migrated);
        AssertUserData(16, 12);
        Scalar(DbPath, "SELECT MAX(version) FROM schema_version").Should().Be(Migrations.All.Max(m => m.Version));
        Scalar(DbPath, "SELECT COUNT(*) FROM meta WHERE key IN ('signature', 'gen')").Should().Be(0);
        new FileInfo(DbPath).Length.Should().BeLessThan(200_000);
        QuickCheckOk(DbPath).Should().BeTrue();
        CorruptCopies().Should().BeEmpty();
        _log.Should().ContainSingle();
        Text(DbPath, "SELECT text FROM clipboard WHERE hash = 'h3'").Should().Be("texto 3");
    }

    [Fact]
    public void AfterMigration_DatabaseOpensNormally_AndRunIsIdempotent()
    {
        BuildLegacy(fileRows: 2000);
        UserDatabaseMaintenance.Run(DbPath, _log.Add).Should().Be(MaintenanceOutcome.Migrated);

        UserDatabaseMaintenance.Run(DbPath, _log.Add).Should().Be(MaintenanceOutcome.NotNeeded);
        using (var c = new Database(DbPath).Open())
        {
            using var cmd = c.CreateCommand();
            cmd.CommandText = "INSERT INTO launches(item_id, ts) VALUES ('nuevo', 1); SELECT COUNT(*) FROM launches";
            Convert.ToInt64(cmd.ExecuteScalar()).Should().Be(17);
        }
        _log.Should().ContainSingle();
    }

    [Fact]
    public void MissingDb_IsLeftAlone()
    {
        UserDatabaseMaintenance.Run(DbPath, _log.Add).Should().Be(MaintenanceOutcome.NotNeeded);
        File.Exists(DbPath).Should().BeFalse();
        _log.Should().BeEmpty();
    }

    [Fact]
    public void FreshDb_HasNoFileTables()
    {
        using (new Database(DbPath).Open()) { }
        Scalar(DbPath, "SELECT COUNT(*) FROM sqlite_master WHERE name LIKE 'files%'").Should().Be(0);
        UserDatabaseMaintenance.Run(DbPath, _log.Add).Should().Be(MaintenanceOutcome.NotNeeded);
    }

    // ---------------------------------------------------------------- rescate

    [Fact]
    public void CorruptInFileTablePages_IsRescued_WithUserDataIntact()
    {
        BuildLegacy();
        Garble(first: 24, stride: 3); // las páginas 1-23 son esquema y raíces de launches/clipboard; el resto, files y files_fts
        var legacyCopy = File.ReadAllBytes(DbPath);

        var outcome = UserDatabaseMaintenance.Run(DbPath, _log.Add, new DateTime(2026, 12, 3, 10, 20, 30));

        outcome.Should().Be(MaintenanceOutcome.Rescued);
        File.Exists(DbPath + "-wal").Should().BeFalse("un WAL ajeno rompería la base nueva"); // antes de que el test abra la base
        AssertUserData(16, 12);
        QuickCheckOk(DbPath).Should().BeTrue();
        var copies = CorruptCopies();
        copies.Should().ContainSingle().Which.Should().EndWith("zerostart.corrupt-20261203-102030.db");
        File.ReadAllBytes(copies[0]).Should().Equal(legacyCopy, "la original queda intacta para análisis");
        Text(DbPath, "SELECT text FROM clipboard WHERE hash = 'h7'").Should().Be("texto 7");
        Scalar(DbPath, "SELECT COUNT(*) FROM launches WHERE item_id = 'app:item15' AND ts = 1700000015").Should().Be(1);
        Scalar(DbPath, "SELECT SUM(pinned) FROM clipboard").Should().Be(6);
        File.Exists(Path.Combine(_dir, "zerostart.rescue.db")).Should().BeFalse();
        _log.Should().ContainSingle().Which.Should().Contain("rescataron 28 filas").And.Contain("zerostart.corrupt-20261203-102030.db");
        using var c = new Database(DbPath).Open(); // y la app puede abrirla
    }

    [Fact]
    public void OnlyTheTwoMostRecentCorruptCopiesAreKept()
    {
        var stamps = new[]
        {
            new DateTime(2026, 12, 1, 8, 0, 0), new DateTime(2026, 12, 2, 8, 0, 0), new DateTime(2026, 12, 3, 8, 0, 0),
        };
        foreach (var t in stamps)
        {
            BuildLegacy(fileRows: 8000);
            Garble(first: 24, stride: 2);
            UserDatabaseMaintenance.Run(DbPath, _log.Add, t).Should().Be(MaintenanceOutcome.Rescued);
            File.Delete(DbPath);
        }

        CorruptCopies().Select(Path.GetFileName).Should().Equal(
            "zerostart.corrupt-20261202-080000.db", "zerostart.corrupt-20261203-080000.db");
    }

    [Fact]
    public void CorruptPageInUserTable_SkipsOnlyThatPage()
    {
        // Muchas filas en launches para que tenga varias hojas; se pisa una hoja del árbol de la tabla.
        BuildLegacy(launches: 6000, fileRows: 10);
        int leaf = SecondLeafOf("launches");
        using (var fs = new FileStream(DbPath, FileMode.Open, FileAccess.ReadWrite))
        {
            var junk = new byte[PageSize];
            Array.Fill(junk, (byte)0xFF);
            fs.Seek((leaf - 1L) * PageSize, SeekOrigin.Begin);
            fs.Write(junk);
        }

        UserDatabaseMaintenance.Run(DbPath, _log.Add).Should().Be(MaintenanceOutcome.Rescued);

        long n = Scalar(DbPath, "SELECT COUNT(*) FROM launches");
        n.Should().BeInRange(4000, 5999, "se perdió la hoja dañada y nada más");
        Scalar(DbPath, "SELECT COUNT(*) FROM clipboard").Should().Be(12);
        QuickCheckOk(DbPath).Should().BeTrue();
    }

    [Fact]
    public void NotADatabase_GetsAFreshDb_AndTheOriginalIsKept()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllBytes(DbPath, Enumerable.Range(0, 20_000).Select(i => (byte)(i * 31)).ToArray());

        UserDatabaseMaintenance.Run(DbPath, _log.Add, new DateTime(2026, 1, 2, 3, 4, 5)).Should().Be(MaintenanceOutcome.Rescued);

        CorruptCopies().Should().ContainSingle();
        AssertUserData(0, 0);
        using var c = new Database(DbPath).Open();
    }

    [Fact]
    public void InterruptedRescue_PromotesTheCompleteTempDb()
    {
        using (var db = new Database(Path.Combine(_dir, "zerostart.rescue.db")))
        using (var c = db.Open())
            Exec(c, "INSERT INTO launches(item_id, ts) VALUES ('a', 1)");
        SqliteConnection.ClearAllPools();

        UserDatabaseMaintenance.Run(DbPath, _log.Add).Should().Be(MaintenanceOutcome.Rescued);

        Scalar(DbPath, "SELECT COUNT(*) FROM launches").Should().Be(1);
        File.Exists(Path.Combine(_dir, "zerostart.rescue.db")).Should().BeFalse();
    }

    // ---------------------------------------------------------------- barrera

    [Fact]
    public async Task Open_WaitsForTheReadyGate()
    {
        var gate = new TaskCompletionSource();
        var db = new Database(DbPath);
        db.SetReadyGate(gate.Task);

        var open = Task.Run(() => db.Open().Dispose());
        await Task.Delay(300);
        open.IsCompleted.Should().BeFalse("el mantenimiento puede estar reemplazando el archivo");
        File.Exists(DbPath).Should().BeFalse();

        gate.SetResult();
        await open.WaitAsync(TimeSpan.FromSeconds(10));
        File.Exists(DbPath).Should().BeTrue();
    }

    [Fact]
    public void IsCorruption_RecognizesCorruptAndNotADb_ButNotBusy()
    {
        File.WriteAllBytes(DbPath, Enumerable.Repeat((byte)'x', 5000).ToArray());
        var act = () => { using var c = new Database(DbPath).Open(); };
        var ex = act.Should().Throw<SqliteException>().Which;
        Database.IsCorruption(ex).Should().BeTrue();
        Database.IsCorruption(new SqliteException("busy", 5)).Should().BeFalse();
        Database.IsCorruption(new IOException()).Should().BeFalse();
    }

    // ---------------------------------------------------------------- utilidades de página

    /// <summary>Segunda hoja del árbol de la tabla (por la raíz, que es una página interior si hay varias hojas).</summary>
    private int SecondLeafOf(string table)
    {
        int root = (int)Scalar(DbPath, $"SELECT rootpage FROM sqlite_master WHERE name = '{table}'");
        var page = new byte[PageSize];
        using var fs = new FileStream(DbPath, FileMode.Open, FileAccess.Read);
        fs.Seek((root - 1L) * PageSize, SeekOrigin.Begin);
        fs.ReadExactly(page);
        page[0].Should().Be(0x05, "la raíz de launches debería ser interior");
        int cells = BinaryPrimitives.ReadUInt16BigEndian(page.AsSpan(3, 2));
        cells.Should().BeGreaterThan(1);
        int cellPtr = BinaryPrimitives.ReadUInt16BigEndian(page.AsSpan(12 + 2, 2)); // celda 1 (la segunda)
        int child = (int)BinaryPrimitives.ReadUInt32BigEndian(page.AsSpan(cellPtr, 4));
        // la hoja no puede ser a su vez interior: se comprueba
        fs.Seek((child - 1L) * PageSize, SeekOrigin.Begin);
        fs.ReadExactly(page);
        page[0].Should().Be(0x0D);
        return child;
    }
}
