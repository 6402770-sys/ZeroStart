using System.Globalization;
using Microsoft.Data.Sqlite;

namespace ZeroStart.Core.Storage;

public enum MaintenanceOutcome
{
    /// <summary>La base no existía o ya estaba sana y migrada: no hizo falta nada.</summary>
    NotNeeded,

    /// <summary>Se quitaron las tablas de archivos (migración 4) y se compactó.</summary>
    Migrated,

    /// <summary>Estaba corrupta: se copió lo legible a una base nueva y la vieja quedó como *.corrupt-*.db.</summary>
    Rescued,

    /// <summary>No se pudo completar por algo que no es corrupción (archivo en uso, disco); se sigue con lo que haya.</summary>
    Failed,
}

/// <summary>
/// Mantenimiento de arranque de zerostart.db (los datos del usuario: launches, clipboard). Corre una vez, en segundo
/// plano, ANTES de que nadie abra conexiones (<see cref="Database.SetReadyGate"/>): (1) si todavía tiene las tablas de
/// archivos de antes de F4c, las quita (migración 4) y hace VACUUM; (2) <c>PRAGMA quick_check</c>; (3) si algo de eso
/// falla por corrupción, rescata fila por fila lo legible a una base nueva, renombra la vieja a
/// <c>zerostart.corrupt-AAAAMMDD-HHmmss.db</c> (quedan como máximo <see cref="KeepCorruptCopies"/>) y pone la nueva en su lugar.
/// Los archivos de la carpeta del portapapeles no se tocan. Nunca lanza: devuelve el resultado y deja una línea de log.
/// </summary>
public static class UserDatabaseMaintenance
{
    public const int KeepCorruptCopies = 2;

    // Lectura fallida seguidas antes de dar por perdido el resto de una tabla (cada una salta un rowid).
    private const int MaxConsecutiveSkips = 20_000;

    // Tablas con datos del usuario. schema_version no se copia: la base nueva ya trae su propio historial.
    private static readonly string[] CopiedTables = ["launches", "clipboard", "meta"];

    public static MaintenanceOutcome Run(string path, Action<string>? log = null, DateTime? now = null)
    {
        try
        {
            string tmp = RescuePath(path);
            if (!File.Exists(path))
            {
                // Rescate interrumpido entre renombrar la corrupta y poner la nueva: la temporal ya estaba completa
                // (la vieja solo se renombra después de terminar de copiar).
                if (File.Exists(tmp))
                {
                    DeleteIfExists(tmp + "-wal");
                    DeleteIfExists(tmp + "-shm");
                    File.Move(tmp, path);
                    log?.Invoke($"{System.IO.Path.GetFileName(path)}: se recuperó la base de un rescate interrumpido.");
                    return MaintenanceOutcome.Rescued;
                }
                return MaintenanceOutcome.NotNeeded;
            }
            DeleteDbFiles(tmp); // restos de un rescate que no terminó

            bool corrupt = false;
            string? reason = null;
            bool migrated = false;
            long before = new FileInfo(path).Length;
            try
            {
                bool legacy, bloated;
                using (var c = OpenRaw(path, SqliteOpenMode.ReadWrite))
                {
                    legacy = TableExists(c, "files") || TableExists(c, "files_fts");
                    long pages = Scalar(c, "PRAGMA page_count"), free = Scalar(c, "PRAGMA freelist_count");
                    bloated = free > 256 && free * 2 > pages; // migración ya aplicada pero VACUUM sin terminar
                }

                if (legacy)
                {
                    using var db = new Database(path); // aplica la migración 4 (quita files/files_fts) y las que falten
                    using var c = db.Open();
                }
                if (legacy || bloated)
                {
                    using var c = OpenRaw(path, SqliteOpenMode.ReadWrite);
                    Exec(c, "VACUUM");
                    Exec(c, "PRAGMA wal_checkpoint(TRUNCATE)");
                    migrated = true;
                }

                using (var c = OpenRaw(path, SqliteOpenMode.ReadWrite))
                {
                    if (!QuickCheckOk(c, out string? detail)) { corrupt = true; reason = detail; }
                }
            }
            catch (SqliteException ex) when (Database.IsCorruption(ex))
            {
                corrupt = true;
                reason = ex.Message;
            }

            if (corrupt) return Rescue(path, reason, log, now ?? DateTime.Now);

            if (migrated)
            {
                SqliteConnection.ClearAllPools();
                long after = new FileInfo(path).Length;
                log?.Invoke($"{System.IO.Path.GetFileName(path)}: tablas de archivos quitadas y base compactada ({before / 1024} KB a {after / 1024} KB).");
                return MaintenanceOutcome.Migrated;
            }
            return MaintenanceOutcome.NotNeeded;
        }
        catch (Exception ex)
        {
            try { log?.Invoke($"{System.IO.Path.GetFileName(path)}: el mantenimiento falló ({ex.GetType().Name}: {ex.Message}); se sigue sin cambios."); }
            catch { /* el log no puede romper el arranque */ }
            return MaintenanceOutcome.Failed;
        }
    }

    // ---------------------------------------------------------------- rescate

    private static MaintenanceOutcome Rescue(string path, string? reason, Action<string>? log, DateTime now)
    {
        string dir = System.IO.Path.GetDirectoryName(path) ?? ".";
        string name = System.IO.Path.GetFileNameWithoutExtension(path);
        string ext = System.IO.Path.GetExtension(path);
        string tmp = RescuePath(path);
        DeleteDbFiles(tmp);

        var counts = new List<string>();
        int total = 0, skipped = 0;
        using (var dstDb = new Database(tmp)) // esquema actual por migraciones
        {
            using var dst = dstDb.Open();
            SqliteConnection? src = null;
            try
            {
                src = OpenRaw(path, SqliteOpenMode.ReadOnly);
                foreach (var table in CopiedTables)
                {
                    int n = 0;
                    try { n = CopyTable(src, dst, table, out int sk); skipped += sk; }
                    catch (SqliteException) { /* la tabla entera es ilegible: queda vacía */ }
                    counts.Add($"{table} {n}");
                    total += n;
                }
            }
            catch (SqliteException) { /* ni se abre (cabecera destruida): queda la base nueva vacía */ }
            finally { src?.Dispose(); }
            Exec(dst, "PRAGMA wal_checkpoint(TRUNCATE)");
        }
        DeleteIfExists(tmp + "-wal");
        DeleteIfExists(tmp + "-shm");

        // Swap. Los -wal/-shm de la vieja se van ANTES: un WAL ajeno junto a la base nueva se le aplicaría y la rompería.
        string corruptPath = UniquePath(System.IO.Path.Combine(dir, $"{name}.corrupt-{now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}{ext}"));
        try
        {
            DeleteIfExists(path + "-wal");
            DeleteIfExists(path + "-shm");
            File.Move(path, corruptPath);
            File.Move(tmp, path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Sin swap no hay cambio: si la vieja ya se había renombrado, se la devuelve.
            try { if (!File.Exists(path) && File.Exists(corruptPath)) File.Move(corruptPath, path); } catch { }
            log?.Invoke($"{System.IO.Path.GetFileName(path)}: corrupta, pero no se pudo reemplazar ({ex.Message}); queda la copia de rescate en {System.IO.Path.GetFileName(tmp)}.");
            return MaintenanceOutcome.Failed;
        }
        PruneCorruptCopies(dir, name, ext, KeepCorruptCopies);

        log?.Invoke($"{System.IO.Path.GetFileName(path)} corrupta ({Shorten(reason)}): se rescataron {total} filas ({string.Join(", ", counts)}; {skipped} lecturas saltadas); " +
                    $"la original quedó como {System.IO.Path.GetFileName(corruptPath)}.");
        return MaintenanceOutcome.Rescued;
    }

    /// <summary>
    /// Copia fila por fila lo legible. Lee por rowid ascendente; si una lectura falla (página corrupta) salta el rowid
    /// siguiente y reintenta, hasta <see cref="MaxConsecutiveSkips"/> fallas seguidas. Solo toca el árbol de la tabla
    /// (no los índices, que la base nueva reconstruye sola).
    /// </summary>
    private static int CopyTable(SqliteConnection src, SqliteConnection dst, string table, out int skips)
    {
        skips = 0;
        var dstCols = Columns(dst, table);
        if (dstCols.Count == 0) return 0;
        var srcCols = Columns(src, table);
        var cols = dstCols.Where(c => srcCols.Contains(c, StringComparer.OrdinalIgnoreCase)).ToList();
        if (cols.Count == 0) return 0;

        string list = string.Join(", ", cols.Select(c => "\"" + c + "\""));
        string where = table == "meta" ? " AND \"key\" NOT IN ('gen', 'last_full_scan', 'signature')" : "";
        string select = $"SELECT rowid, {list} FROM \"{table}\" WHERE rowid > $last{where} ORDER BY rowid";
        string insert = $"INSERT OR IGNORE INTO \"{table}\" ({list}) VALUES ({string.Join(", ", cols.Select((_, i) => "$v" + i))})";

        int copied = 0, consecutive = 0;
        long last = 0;
        using var tx = dst.BeginTransaction();
        using var ins = dst.CreateCommand();
        ins.Transaction = tx;
        ins.CommandText = insert;
        for (int i = 0; i < cols.Count; i++) ins.Parameters.AddWithValue("$v" + i, DBNull.Value);

        while (true)
        {
            bool progressed = false;
            try
            {
                using var cmd = src.CreateCommand();
                cmd.CommandText = select;
                cmd.Parameters.AddWithValue("$last", last);
                using var r = cmd.ExecuteReader();
                while (r.Read())
                {
                    last = r.GetInt64(0);
                    progressed = true;
                    for (int i = 0; i < cols.Count; i++) ins.Parameters[i].Value = r.GetValue(i + 1);
                    try { copied += ins.ExecuteNonQuery(); }
                    catch (SqliteException) { /* fila que la base nueva no acepta: se omite */ }
                }
                break;
            }
            catch (SqliteException)
            {
                skips++;
                consecutive = progressed ? 1 : consecutive + 1;
                if (consecutive > MaxConsecutiveSkips) break;
                last++; // salta el rowid que no se pudo leer
            }
        }
        tx.Commit();
        return copied;
    }

    private static void PruneCorruptCopies(string dir, string name, string ext, int keep)
    {
        try
        {
            var copies = Directory.EnumerateFiles(dir, $"{name}.corrupt-*{ext}")
                .Where(f => f.EndsWith(ext, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(f => System.IO.Path.GetFileName(f), StringComparer.Ordinal)
                .Skip(keep);
            foreach (var f in copies)
            {
                DeleteIfExists(f);
                DeleteIfExists(f + "-wal");
                DeleteIfExists(f + "-shm");
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* se limpia en el próximo rescate */ }
    }

    // ---------------------------------------------------------------- utilidades

    private static string RescuePath(string path) =>
        System.IO.Path.Combine(System.IO.Path.GetDirectoryName(path) ?? ".",
            System.IO.Path.GetFileNameWithoutExtension(path) + ".rescue" + System.IO.Path.GetExtension(path));

    private static string UniquePath(string path)
    {
        if (!File.Exists(path)) return path;
        string dir = System.IO.Path.GetDirectoryName(path) ?? ".";
        string name = System.IO.Path.GetFileNameWithoutExtension(path);
        string ext = System.IO.Path.GetExtension(path);
        for (int i = 1; ; i++)
        {
            string p = System.IO.Path.Combine(dir, $"{name}-{i}{ext}");
            if (!File.Exists(p)) return p;
        }
    }

    private static string Shorten(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return "sin detalle";
        s = s.ReplaceLineEndings(" ");
        return s.Length <= 120 ? s : s[..120] + "…";
    }

    private static SqliteConnection OpenRaw(string path, SqliteOpenMode mode)
    {
        var conn = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = mode,
            Pooling = false,
        }.ToString());
        try { conn.Open(); return conn; }
        catch { conn.Dispose(); throw; }
    }

    private static void DeleteDbFiles(string path)
    {
        DeleteIfExists(path);
        DeleteIfExists(path + "-wal");
        DeleteIfExists(path + "-shm");
    }

    private static void DeleteIfExists(string path)
    {
        if (File.Exists(path)) File.Delete(path);
    }

    private static void Exec(SqliteConnection c, string sql)
    {
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    private static long Scalar(SqliteConnection c, string sql)
    {
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        return Convert.ToInt64(cmd.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    private static bool TableExists(SqliteConnection c, string name)
    {
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT 1 FROM sqlite_master WHERE type IN ('table', 'view') AND name = $n";
        cmd.Parameters.AddWithValue("$n", name);
        return cmd.ExecuteScalar() is not null;
    }

    private static List<string> Columns(SqliteConnection c, string table)
    {
        var cols = new List<string>();
        using var cmd = c.CreateCommand();
        cmd.CommandText = $"PRAGMA table_info(\"{table}\")";
        using var r = cmd.ExecuteReader();
        while (r.Read()) cols.Add(r.GetString(1));
        return cols;
    }

    private static bool QuickCheckOk(SqliteConnection c, out string? detail)
    {
        detail = null;
        using var cmd = c.CreateCommand();
        cmd.CommandText = "PRAGMA quick_check";
        using var r = cmd.ExecuteReader();
        bool first = true;
        while (r.Read())
        {
            string v = r.GetString(0);
            if (first && v == "ok") { first = false; continue; }
            detail = v;
            return false;
        }
        return true;
    }
}
