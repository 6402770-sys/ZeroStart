using FluentAssertions;
using Microsoft.Data.Sqlite;
using ZeroStart.Core.Storage;

namespace ZeroStart.Core.Tests.Storage;

public sealed class DatabaseTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "zs-db-" + Guid.NewGuid().ToString("N"));
    private string DbPath => Path.Combine(_dir, "test.db");

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(_dir, true); } catch { }
    }

    private static long Scalar(SqliteConnection c, string sql)
    {
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        return Convert.ToInt64(cmd.ExecuteScalar());
    }

    [Fact]
    public void FreshDb_IsMigrated_AndPragmasApplied()
    {
        var db = new Database(DbPath);
        using var c = db.Open();
        Scalar(c, "SELECT COUNT(*) FROM sqlite_master WHERE name='launches'").Should().Be(1);
        Scalar(c, "SELECT MAX(version) FROM schema_version").Should().Be(Migrations.All.Max(m => m.Version));
        Scalar(c, "PRAGMA foreign_keys").Should().Be(1);
        Scalar(c, "PRAGMA cache_size").Should().Be(-2000);
        Scalar(c, "PRAGMA mmap_size").Should().Be(0);
        using var cmd = c.CreateCommand();
        cmd.CommandText = "PRAGMA journal_mode";
        ((string)cmd.ExecuteScalar()!).Should().Be("wal");
    }

    [Fact]
    public void Reopen_IsIdempotent()
    {
        using (var c = new Database(DbPath).Open())
            Scalar(c, "INSERT INTO launches(item_id, ts) VALUES ('a', 1); SELECT 1").Should().Be(1);

        using var c2 = new Database(DbPath).Open();
        Scalar(c2, "SELECT COUNT(*) FROM schema_version").Should().Be(Migrations.All.Count);
        Scalar(c2, "SELECT COUNT(*) FROM launches").Should().Be(1);
    }

    [Fact]
    public void AppendedMigration_IsApplied_OnReopen()
    {
        using (new Database(DbPath).Open()) { }

        int next = Migrations.All.Max(m => m.Version) + 1;
        var extended = Migrations.All.Append(new Migration(next, "CREATE TABLE extra(x INTEGER)")).ToList();
        using var c = new Database(DbPath, extended).Open();
        Scalar(c, "SELECT COUNT(*) FROM sqlite_master WHERE name='extra'").Should().Be(1);
        Scalar(c, "SELECT MAX(version) FROM schema_version").Should().Be(next);
    }
}
