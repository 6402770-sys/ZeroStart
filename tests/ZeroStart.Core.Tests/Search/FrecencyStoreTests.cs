using FluentAssertions;
using Microsoft.Data.Sqlite;
using ZeroStart.Core.Search;
using ZeroStart.Core.Storage;

namespace ZeroStart.Core.Tests.Search;

public sealed class FrecencyStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "zs-fr-" + Guid.NewGuid().ToString("N"));
    private Database Db => new(Path.Combine(_dir, "t.db"));

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(_dir, true); } catch { }
    }

    private sealed class FakeClock(DateTimeOffset start) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = start;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    [Fact]
    public async Task Record_UpdatesMemoryImmediately_AndPersists()
    {
        var clock = new FakeClock(DateTimeOffset.UtcNow);
        await using (var s = new FrecencyStore(Db, clock))
        {
            s.Boost("a").Should().Be(0);
            s.Record("a");
            s.Boost("a").Should().BeApproximately(0.2, 1e-6);
            await s.FlushAsync();
        }
        await using var s2 = new FrecencyStore(Db, clock);
        s2.Boost("a").Should().BeApproximately(0.2, 1e-6);
    }

    [Fact]
    public async Task Boost_DecaysWithSevenDayTau_AndCapsAtOne()
    {
        var clock = new FakeClock(DateTimeOffset.UtcNow);
        await using var s = new FrecencyStore(Db, clock);
        s.Record("a");
        clock.Now += TimeSpan.FromDays(7);
        s.Boost("a").Should().BeApproximately(Math.Exp(-1) / 5, 1e-6);

        for (int i = 0; i < 20; i++) s.Record("hot");
        s.Boost("hot").Should().Be(1.0);
    }

    [Fact]
    public async Task Startup_PrunesOldRows_AndCapsPerItem()
    {
        var now = DateTimeOffset.UtcNow;
        var db = Db;
        using (var c = db.Open())
        using (var tx = c.BeginTransaction())
        {
            void Ins(string id, long ts)
            {
                using var cmd = c.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = "INSERT INTO launches(item_id, ts) VALUES ($i, $t)";
                cmd.Parameters.AddWithValue("$i", id);
                cmd.Parameters.AddWithValue("$t", ts);
                cmd.ExecuteNonQuery();
            }
            Ins("old", now.AddDays(-100).ToUnixTimeSeconds());
            for (int i = 0; i < 80; i++) Ins("busy", now.AddMinutes(-i).ToUnixTimeSeconds());
            tx.Commit();
        }

        await using var s = new FrecencyStore(db, new FakeClock(now));
        s.Boost("old").Should().Be(0);
        s.Boost("busy").Should().Be(1.0);

        using var c2 = db.Open();
        using var q = c2.CreateCommand();
        q.CommandText = "SELECT COUNT(*) FROM launches";
        Convert.ToInt64(q.ExecuteScalar()).Should().Be(50);
    }

    [Fact]
    public async Task Recent_ReturnsLastLaunchFirst_WithTimestamps()
    {
        var start = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        var clock = new FakeClock(start);
        await using var s = new FrecencyStore(Db, clock);
        s.Record("a");
        clock.Now = start.AddMinutes(1);
        s.Record("b");
        clock.Now = start.AddMinutes(2);
        s.Record("c");
        clock.Now = start.AddMinutes(3);
        s.Record("a"); // a vuelve al tope

        var recent = s.Recent(2);
        recent.Should().HaveCount(2);
        recent[0].Id.Should().Be("a");
        recent[0].At.Should().Be(start.AddMinutes(3));
        recent[1].Id.Should().Be("c");
        s.Recent(10).Should().HaveCount(3);
        s.Recent(0).Should().BeEmpty();
    }
}
