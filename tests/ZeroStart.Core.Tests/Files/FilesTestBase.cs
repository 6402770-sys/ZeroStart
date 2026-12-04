using Microsoft.Data.Sqlite;
using ZeroStart.Core.Clipboard;
using ZeroStart.Core.Files;
using ZeroStart.Core.Settings;
using ZeroStart.Core.Storage;

namespace ZeroStart.Core.Tests.Files;

/// <summary>Directorio temporal + base temporal (nunca AppData\ZeroStart) y utilidades de espera.</summary>
public abstract class FilesTestBase : IDisposable
{
    protected string Tmp { get; } = Path.Combine(Path.GetTempPath(), "zs-files-" + Guid.NewGuid().ToString("N"));
    protected string Root => Path.Combine(Tmp, "root");
    protected string DbPath => Path.Combine(Tmp, "db", "test.db");
    protected FilesDatabase Db { get; }
    private readonly List<IDisposable> _disposables = [];

    protected FilesTestBase()
    {
        Directory.CreateDirectory(Root);
        Db = new FilesDatabase(DbPath);
    }

    protected T Track<T>(T d) where T : IDisposable { _disposables.Add(d); return d; }

    public void Dispose()
    {
        foreach (var d in _disposables) d.Dispose();
        Db.Dispose();
        SqliteConnection.ClearAllPools();
        for (int i = 0; i < 5; i++)
        {
            try { Directory.Delete(Tmp, true); break; } catch { Thread.Sleep(100); }
        }
    }

    protected FilesSettings Settings(params string[] roots) => new() { IndexedFolders = roots.Length == 0 ? [Root] : roots };

    protected FileIndexer NewIndexer(FilesSettings? settings = null, IndexerGate? gate = null, TimeSpan? quiet = null) =>
        // Sin raíces secundarias reales: los tests no recorren Archivos de programa ni las unidades del equipo.
        Track(new FileIndexer(Db, settings ?? Settings(), gate, quietPeriod: quiet ?? TimeSpan.FromMilliseconds(150),
            lightRoots: () => [], driveRoots: () => []));

    protected string Touch(string rel, string content = "x")
    {
        string p = Path.Combine(Root, rel);
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        File.WriteAllText(p, content);
        return p;
    }

    protected List<string> Paths()
    {
        using var c = Db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT path FROM files ORDER BY path";
        using var r = cmd.ExecuteReader();
        var list = new List<string>();
        while (r.Read()) list.Add(r.GetString(0));
        return list;
    }

    protected long Scalar(string sql)
    {
        using var c = Db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        return Convert.ToInt64(cmd.ExecuteScalar());
    }

    protected static async Task<bool> WaitFor(Func<bool> condition, int timeoutMs = 15000)
    {
        var end = Environment.TickCount64 + timeoutMs;
        while (Environment.TickCount64 < end)
        {
            if (condition()) return true;
            await Task.Delay(40);
        }
        return condition();
    }

    protected static Task<bool> WaitIdle(FileIndexer ix, int timeoutMs = 30000) =>
        WaitFor(() => ix.Status.State == IndexerState.Idle, timeoutMs);

    /// <summary>Inserta una fila directamente (para tests del provider, sin tocar el disco).</summary>
    protected void InsertRow(string path, bool isDir = false, long mtime = 0, string root = @"C:\r")
    {
        using var c = Db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "INSERT INTO files(path, name, dir, is_dir, size, mtime, root) VALUES ($p, $n, $d, $i, 0, $m, $r)";
        cmd.Parameters.AddWithValue("$p", path);
        cmd.Parameters.AddWithValue("$n", Path.GetFileName(path));
        cmd.Parameters.AddWithValue("$d", Path.GetDirectoryName(path)!);
        cmd.Parameters.AddWithValue("$i", isDir ? 1 : 0);
        cmd.Parameters.AddWithValue("$m", mtime);
        cmd.Parameters.AddWithValue("$r", root);
        cmd.ExecuteNonQuery();
    }

    protected sealed class FakeClipboard : IClipboardWriter
    {
        public List<string> Texts { get; } = [];
        public Task SetTextAsync(string text) { Texts.Add(text); return Task.CompletedTask; }
    }
}
