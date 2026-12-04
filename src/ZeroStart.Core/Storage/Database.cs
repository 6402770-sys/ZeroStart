using Microsoft.Data.Sqlite;

namespace ZeroStart.Core.Storage;

/// <summary>
/// Fábrica de conexiones SQLite de vida corta (una por operación, sin pooling: al cerrar se libera el archivo y
/// la memoria). La primera apertura aplica las migraciones pendientes.
/// </summary>
public sealed class Database : IDisposable
{
    private SqliteConnection? _anchor;

    private readonly string _connectionString;
    private readonly IReadOnlyList<Migration> _migrations;
    private readonly object _gate = new();
    private volatile bool _migrated;

    public Database() : this(AppPaths.DatabaseFile) { }

    public Database(string path, IReadOnlyList<Migration>? migrations = null)
    {
        Path = path;
        _migrations = migrations ?? Migrations.All;
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = false,
            ForeignKeys = true,
        }.ToString();
    }

    public string Path { get; }

    /// <summary>
    /// true si es una corrupción del archivo (SQLITE_CORRUPT 11 o SQLITE_NOTADB 26, también sus códigos extendidos,
    /// p. ej. CORRUPT_VTAB de FTS5).
    /// </summary>
    public static bool IsCorruption(Exception ex) =>
        ex is SqliteException { SqliteErrorCode: var code } && ((code & 0xFF) is 11 or 26);

    /// <summary>
    /// Hasta que <paramref name="ready"/> termine, <see cref="Open"/> y <see cref="HoldOpen"/> esperan: es la barrera
    /// del mantenimiento de arranque (<see cref="UserDatabaseMaintenance"/>), que puede migrar, rescatar y reemplazar
    /// el archivo y por eso no admite otras conexiones. No debe fallar nunca (el mantenimiento atrapa todo); si falla,
    /// se sigue con lo que haya. Una vez completa, el costo es una comparación.
    /// </summary>
    public void SetReadyGate(Task ready) => _ready = ready;

    private volatile Task? _ready;

    private void WaitReady()
    {
        var t = _ready;
        if (t is null || t.IsCompleted) return;
        try { t.Wait(); } catch { /* ya registrado por quien lo corrió */ }
    }

    /// <summary>
    /// Mantiene una conexión ociosa abierta (sin trabajo): con WAL, abrir/cerrar la única conexión activa fuerza el
    /// recovery del índice WAL y el checkpoint al cerrar, y dos providers que abren a la vez en cada tecla se pisan
    /// (espera de ~150 ms por el backoff de SQLite). La app la llama una vez; los tests no.
    /// </summary>
    public void HoldOpen()
    {
        WaitReady();
        lock (_gate)
        {
            if (_anchor is not null) return;
            if (!_migrated) Migrate();
            _anchor = OpenRaw();
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _anchor?.Dispose();
            _anchor = null;
        }
    }

    /// <summary>Abre una conexión nueva con los PRAGMAs aplicados. El llamador la dispone.</summary>
    public SqliteConnection Open()
    {
        WaitReady();
        if (!_migrated) Migrate();
        return OpenRaw();
    }

    private SqliteConnection OpenRaw()
    {
        string? dir = System.IO.Path.GetDirectoryName(Path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        var conn = new SqliteConnection(_connectionString);
        try
        {
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText =
                "PRAGMA journal_mode=WAL; PRAGMA synchronous=NORMAL; PRAGMA cache_size=-2000; " +
                "PRAGMA mmap_size=0; PRAGMA temp_store=MEMORY; PRAGMA foreign_keys=ON;";
            cmd.ExecuteNonQuery();
            return conn;
        }
        catch
        {
            conn.Dispose();
            throw;
        }
    }

    private void Migrate()
    {
        lock (_gate)
        {
            if (_migrated) return;
            using var conn = OpenRaw();

            using (var create = conn.CreateCommand())
            {
                create.CommandText =
                    "CREATE TABLE IF NOT EXISTS schema_version (version INTEGER PRIMARY KEY, applied_at INTEGER NOT NULL)";
                create.ExecuteNonQuery();
            }

            long current;
            using (var q = conn.CreateCommand())
            {
                q.CommandText = "SELECT COALESCE(MAX(version), 0) FROM schema_version";
                current = (long)q.ExecuteScalar()!;
            }

            foreach (var m in _migrations.OrderBy(x => x.Version))
            {
                if (m.Version <= current) continue;
                using var tx = conn.BeginTransaction();
                using (var cmd = conn.CreateCommand())
                {
                    cmd.Transaction = tx;
                    cmd.CommandText = m.Sql;
                    cmd.ExecuteNonQuery();
                }
                using (var ins = conn.CreateCommand())
                {
                    ins.Transaction = tx;
                    ins.CommandText = "INSERT INTO schema_version(version, applied_at) VALUES ($v, $t)";
                    ins.Parameters.AddWithValue("$v", m.Version);
                    ins.Parameters.AddWithValue("$t", DateTimeOffset.UtcNow.ToUnixTimeSeconds());
                    ins.ExecuteNonQuery();
                }
                tx.Commit();
                current = m.Version;
            }
            _migrated = true;
        }
    }
}
