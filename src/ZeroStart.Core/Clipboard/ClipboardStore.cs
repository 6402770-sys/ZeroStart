using Microsoft.Data.Sqlite;
using ZeroStart.Core.Settings;
using ZeroStart.Core.Storage;

namespace ZeroStart.Core.Clipboard;

/// <summary>
/// Historial del portapapeles sobre SQLite (tabla clipboard). Una conexión de vida corta por operación.
/// Dedupe por hash: reinsertar algo existente solo actualiza LastUsed (sube al tope). La retención corre al insertar
/// y al arrancar (<see cref="ApplyRetention"/>); nunca por timer.
/// </summary>
public sealed class ClipboardStore
{
    private const string Columns = "id, kind, text, image_path, width, height, hash, source_app, created, last_used, pinned";

    private readonly Database _db;
    private readonly Func<ClipboardSettings> _settings;
    private readonly Func<DateTimeOffset> _clock;
    private readonly object _gate = new();
    private long _lastStamp;

    /// <param name="settings">Se lee en cada operación (los cambios se aplican en caliente).</param>
    /// <param name="imagesDir">Carpeta de los PNG (por defecto %LOCALAPPDATA%\ZeroStart\clipboard).</param>
    public ClipboardStore(Database db, Func<ClipboardSettings> settings, string? imagesDir = null,
        Func<DateTimeOffset>? clock = null)
    {
        _db = db;
        _settings = settings;
        ImagesDir = imagesDir ?? AppPaths.ClipboardDir;
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    public string ImagesDir { get; }

    public string ImagePathFor(string hash) => Path.Combine(ImagesDir, hash + ".png");

    /// <summary>Marca de tiempo en ms, estrictamente creciente (desempata orden dentro del mismo milisegundo).</summary>
    private long Stamp()
    {
        lock (_gate)
        {
            long now = _clock().ToUnixTimeMilliseconds();
            if (now <= _lastStamp) now = _lastStamp + 1;
            return _lastStamp = now;
        }
    }

    public bool Exists(string hash)
    {
        using var conn = _db.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT 1 FROM clipboard WHERE hash = $h";
        cmd.Parameters.AddWithValue("$h", hash);
        return cmd.ExecuteScalar() is not null;
    }

    /// <summary>Si el hash ya existe, lo sube al tope y devuelve true.</summary>
    public bool TouchByHash(string hash)
    {
        using var conn = _db.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE clipboard SET last_used = $t WHERE hash = $h";
        cmd.Parameters.AddWithValue("$t", Stamp());
        cmd.Parameters.AddWithValue("$h", hash);
        return cmd.ExecuteNonQuery() > 0;
    }

    /// <summary>Inserta (o sube al tope si el hash ya existía) y aplica la retención. Devuelve la entrada vigente.</summary>
    public ClipboardEntry Add(NewClipboardEntry e)
    {
        ClipboardEntry entry;
        using (var conn = _db.Open())
        {
            long now = Stamp();
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText =
                    "INSERT INTO clipboard (kind, text, image_path, width, height, hash, source_app, created, last_used, pinned) " +
                    "VALUES ($k, $t, $p, $w, $h, $hash, $app, $now, $now, 0) " +
                    "ON CONFLICT(hash) DO UPDATE SET last_used = $now";
                cmd.Parameters.AddWithValue("$k", (int)e.Kind);
                cmd.Parameters.AddWithValue("$t", e.Kind == ClipboardKind.Files ? string.Join('\n', e.Files) : (object?)e.Text ?? DBNull.Value);
                cmd.Parameters.AddWithValue("$p", (object?)e.ImagePath ?? DBNull.Value);
                cmd.Parameters.AddWithValue("$w", e.Width);
                cmd.Parameters.AddWithValue("$h", e.Height);
                cmd.Parameters.AddWithValue("$hash", e.Hash);
                cmd.Parameters.AddWithValue("$app", (object?)e.SourceApp ?? DBNull.Value);
                cmd.Parameters.AddWithValue("$now", now);
                cmd.ExecuteNonQuery();
            }
            using var sel = conn.CreateCommand();
            sel.CommandText = $"SELECT {Columns} FROM clipboard WHERE hash = $hash";
            sel.Parameters.AddWithValue("$hash", e.Hash);
            using var r = sel.ExecuteReader();
            r.Read();
            entry = Read(r);
        }
        ApplyRetention();
        return entry;
    }

    /// <summary>
    /// Entradas con el texto/rutas que contienen <paramref name="text"/> (sin mayúsculas; vacío = todas).
    /// Fijadas primero, luego LastUsed descendente.
    /// </summary>
    public IReadOnlyList<ClipboardEntry> Search(string text, int limit)
    {
        var list = new List<ClipboardEntry>(Math.Min(limit, 64));
        if (limit <= 0) return list;
        bool all = string.IsNullOrEmpty(text);
        using var conn = _db.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"SELECT {Columns} FROM clipboard ORDER BY pinned DESC, last_used DESC, id DESC";
        using var r = cmd.ExecuteReader();
        while (list.Count < limit && r.Read())
        {
            if (!all)
            {
                string? t = r.IsDBNull(2) ? null : r.GetString(2);
                if (t is null || t.IndexOf(text, StringComparison.OrdinalIgnoreCase) < 0) continue;
            }
            list.Add(Read(r));
        }
        return list;
    }

    public void MarkUsed(long id) => Exec("UPDATE clipboard SET last_used = $t WHERE id = $id", ("$t", Stamp()), ("$id", id));

    public void SetPinned(long id, bool pinned) =>
        Exec("UPDATE clipboard SET pinned = $p WHERE id = $id", ("$p", pinned ? 1 : 0), ("$id", id));

    public void Delete(long id)
    {
        string? png = null;
        using (var conn = _db.Open())
        {
            using (var sel = conn.CreateCommand())
            {
                sel.CommandText = "SELECT image_path FROM clipboard WHERE id = $id";
                sel.Parameters.AddWithValue("$id", id);
                if (sel.ExecuteScalar() is string s) png = s;
            }
            using var del = conn.CreateCommand();
            del.CommandText = "DELETE FROM clipboard WHERE id = $id";
            del.Parameters.AddWithValue("$id", id);
            del.ExecuteNonQuery();
        }
        DeleteFile(png);
    }

    /// <summary>Borra todas las entradas NO fijadas (y sus PNG). Devuelve cuántas se borraron.</summary>
    public int ClearUnpinned()
    {
        var png = new List<string>();
        int deleted;
        using (var conn = _db.Open())
        {
            using var tx = conn.BeginTransaction();
            deleted = DeleteWhere(conn, tx, "pinned = 0", png);
            tx.Commit();
        }
        foreach (var p in png) DeleteFile(p);
        return deleted;
    }

    /// <summary>
    /// Borra las NO fijadas con más de MaxDays (por último uso) y las que exceden MaxEntries (las más viejas), junto
    /// con su PNG. Las fijadas nunca se borran. Devuelve cuántas se borraron.
    /// </summary>
    public int ApplyRetention()
    {
        var s = _settings();
        var png = new List<string>();
        int deleted = 0;
        using (var conn = _db.Open())
        {
            using var tx = conn.BeginTransaction();
            long cutoff = _clock().AddDays(-Math.Max(0, s.MaxDays)).ToUnixTimeMilliseconds();
            deleted += DeleteWhere(conn, tx, "pinned = 0 AND last_used < $cut", png, ("$cut", cutoff));
            deleted += DeleteWhere(conn, tx,
                "id IN (SELECT id FROM clipboard WHERE pinned = 0 ORDER BY last_used DESC, id DESC LIMIT -1 OFFSET $max)",
                png, ("$max", Math.Max(0, s.MaxEntries)));
            tx.Commit();
        }
        foreach (var p in png) DeleteFile(p);
        return deleted;
    }

    private static int DeleteWhere(SqliteConnection conn, SqliteTransaction tx, string where, List<string> png,
        params (string Name, object Value)[] args)
    {
        using (var sel = conn.CreateCommand())
        {
            sel.Transaction = tx;
            sel.CommandText = "SELECT image_path FROM clipboard WHERE image_path IS NOT NULL AND " + where;
            foreach (var (n, v) in args) sel.Parameters.AddWithValue(n, v);
            using var r = sel.ExecuteReader();
            while (r.Read()) png.Add(r.GetString(0));
        }
        using var del = conn.CreateCommand();
        del.Transaction = tx;
        del.CommandText = "DELETE FROM clipboard WHERE " + where;
        foreach (var (n, v) in args) del.Parameters.AddWithValue(n, v);
        return del.ExecuteNonQuery();
    }

    private void Exec(string sql, params (string Name, object Value)[] args)
    {
        using var conn = _db.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        foreach (var (n, v) in args) cmd.Parameters.AddWithValue(n, v);
        cmd.ExecuteNonQuery();
    }

    private static void DeleteFile(string? path)
    {
        if (string.IsNullOrEmpty(path)) return;
        try { File.Delete(path); } catch { /* en uso o ya borrado */ }
    }

    private static ClipboardEntry Read(SqliteDataReader r)
    {
        var kind = (ClipboardKind)r.GetInt32(1);
        string? text = r.IsDBNull(2) ? null : r.GetString(2);
        IReadOnlyList<string> files = kind == ClipboardKind.Files && text is not null
            ? text.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            : [];
        return new ClipboardEntry(
            r.GetInt64(0), kind,
            kind == ClipboardKind.Text ? text : null,
            files,
            r.IsDBNull(3) ? null : r.GetString(3),
            r.GetInt32(4), r.GetInt32(5), r.GetString(6),
            r.IsDBNull(7) ? null : r.GetString(7),
            DateTimeOffset.FromUnixTimeMilliseconds(r.GetInt64(8)),
            DateTimeOffset.FromUnixTimeMilliseconds(r.GetInt64(9)),
            r.GetInt32(10) != 0);
    }
}
