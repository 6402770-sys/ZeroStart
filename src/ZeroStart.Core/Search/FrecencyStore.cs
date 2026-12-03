using System.Threading.Channels;
using ZeroStart.Core.Storage;

namespace ZeroStart.Core.Search;

/// <summary>
/// Frecencia de lanzamientos: boost = min(1, Σ exp(-edadDías/7) / 5). Todo vive en memoria (cargado una vez al
/// construir); las escrituras a SQLite van por una cola en segundo plano (sin polling: espera en un Channel).
/// </summary>
public sealed class FrecencyStore : IAsyncDisposable
{
    private const int KeepDays = 90;
    private const int MaxLaunchesPerItem = 50;
    private const double TauSeconds = 7 * 86400.0;
    private const double Saturation = 5.0;

    private readonly Database _db;
    private readonly TimeProvider _clock;
    private readonly Action<Exception>? _onError;
    private readonly object _gate = new();
    // Σ exp(-edad/τ) se mantiene incrementalmente: sum(t) = sum(t0)·exp(-(t-t0)/τ) (+1 por lanzamiento).
    private readonly Dictionary<string, Entry> _items = new(StringComparer.Ordinal);
    private readonly Channel<WorkItem> _queue = Channel.CreateUnbounded<WorkItem>(
        new UnboundedChannelOptions { SingleReader = true });
    private readonly Task _writer;

    private sealed class Entry { public double Sum; public long Ts; }
    private readonly record struct WorkItem(string? ItemId, long Ts, TaskCompletionSource? Flush);

    public FrecencyStore(Database db, TimeProvider? clock = null, Action<Exception>? onError = null)
    {
        _db = db;
        _clock = clock ?? TimeProvider.System;
        _onError = onError;
        PruneAndLoad();
        _writer = Task.Run(WriteLoopAsync);
    }

    /// <summary>Registra un lanzamiento: actualiza memoria al instante y persiste en segundo plano.</summary>
    public void Record(string itemId)
    {
        long now = Now();
        lock (_gate) Add(itemId, now);
        _queue.Writer.TryWrite(new WorkItem(itemId, now, null));
    }

    /// <summary>0..1.</summary>
    public double Boost(string itemId)
    {
        Entry? e;
        double sum;
        lock (_gate)
        {
            if (!_items.TryGetValue(itemId, out e)) return 0;
            sum = e.Sum * Math.Exp(-Math.Max(0, Now() - e.Ts) / TauSeconds);
        }
        return Math.Min(1.0, sum / Saturation);
    }

    /// <summary>Los <paramref name="count"/> items lanzados más recientemente (último lanzamiento primero).</summary>
    public IReadOnlyList<(string Id, DateTimeOffset At)> Recent(int count)
    {
        if (count <= 0) return [];
        (string Id, long Ts)[] all;
        lock (_gate)
        {
            all = new (string, long)[_items.Count];
            int i = 0;
            foreach (var kv in _items) all[i++] = (kv.Key, kv.Value.Ts);
        }
        Array.Sort(all, static (a, b) => b.Ts.CompareTo(a.Ts));
        int n = Math.Min(count, all.Length);
        var result = new (string, DateTimeOffset)[n];
        for (int i = 0; i < n; i++) result[i] = (all[i].Id, DateTimeOffset.FromUnixTimeSeconds(all[i].Ts));
        return result;
    }

    /// <summary>Espera a que se persistan los lanzamientos encolados hasta ahora.</summary>
    public Task FlushAsync()
    {
        var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!_queue.Writer.TryWrite(new WorkItem(null, 0, tcs))) return Task.CompletedTask;
        return tcs.Task;
    }

    public async ValueTask DisposeAsync()
    {
        _queue.Writer.TryComplete();
        await _writer.ConfigureAwait(false);
    }

    private long Now() => _clock.GetUtcNow().ToUnixTimeSeconds();

    private void Add(string itemId, long ts)
    {
        if (!_items.TryGetValue(itemId, out var e))
        {
            _items[itemId] = new Entry { Sum = 1, Ts = ts };
            return;
        }
        e.Sum = e.Sum * Math.Exp(-Math.Max(0, ts - e.Ts) / TauSeconds) + 1;
        e.Ts = Math.Max(e.Ts, ts);
    }

    private void PruneAndLoad()
    {
        long cutoff = Now() - KeepDays * 86400L;
        using var conn = _db.Open();

        using (var prune = conn.CreateCommand())
        {
            prune.CommandText = """
                DELETE FROM launches WHERE ts < $cutoff;
                DELETE FROM launches WHERE rowid IN (
                    SELECT rowid FROM (
                        SELECT rowid, ROW_NUMBER() OVER (PARTITION BY item_id ORDER BY ts DESC) AS rn FROM launches)
                    WHERE rn > $max);
                """;
            prune.Parameters.AddWithValue("$cutoff", cutoff);
            prune.Parameters.AddWithValue("$max", MaxLaunchesPerItem);
            prune.ExecuteNonQuery();
        }

        using var q = conn.CreateCommand();
        q.CommandText = "SELECT item_id, ts FROM launches ORDER BY ts ASC";
        using var r = q.ExecuteReader();
        lock (_gate)
            while (r.Read()) Add(r.GetString(0), r.GetInt64(1));
    }

    private async Task WriteLoopAsync()
    {
        var reader = _queue.Reader;
        var batch = new List<WorkItem>(32);
        try
        {
            while (await reader.WaitToReadAsync().ConfigureAwait(false))
            {
                batch.Clear();
                while (batch.Count < 64 && reader.TryRead(out var w)) batch.Add(w);
                WriteBatch(batch);
                foreach (var w in batch) w.Flush?.TrySetResult();
            }
        }
        catch (Exception ex)
        {
            _onError?.Invoke(ex);
        }
    }

    private void WriteBatch(List<WorkItem> batch)
    {
        bool any = false;
        foreach (var w in batch) if (w.ItemId is not null) { any = true; break; }
        if (!any) return;
        try
        {
            using var conn = _db.Open();
            using var tx = conn.BeginTransaction();
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = "INSERT INTO launches(item_id, ts) VALUES ($id, $ts)";
            var pId = cmd.Parameters.Add("$id", Microsoft.Data.Sqlite.SqliteType.Text);
            var pTs = cmd.Parameters.Add("$ts", Microsoft.Data.Sqlite.SqliteType.Integer);
            foreach (var w in batch)
            {
                if (w.ItemId is null) continue;
                pId.Value = w.ItemId;
                pTs.Value = w.Ts;
                cmd.ExecuteNonQuery();
            }
            tx.Commit();
        }
        catch (Exception ex)
        {
            _onError?.Invoke(ex);
        }
    }
}
