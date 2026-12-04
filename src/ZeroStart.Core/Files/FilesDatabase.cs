using Microsoft.Data.Sqlite;
using ZeroStart.Core.Storage;

namespace ZeroStart.Core.Files;

/// <summary>El índice no está disponible ahora (recuperación en curso o desactivado hasta el próximo arranque).</summary>
public sealed class IndexUnavailableException : InvalidOperationException
{
    public IndexUnavailableException() : base("El índice de archivos no está disponible.") { }
}

public enum RecoveryReason
{
    /// <summary>Se detectó corrupción: cuenta contra el límite de una recuperación por sesión.</summary>
    Corruption,

    /// <summary>Cambio de modo de indexación o "Reindexar" con el índice desactivado: rehabilita el índice.</summary>
    Requested,
}

/// <summary>
/// files.db: el índice de archivos, descartable. Mientras el archivo esté sano se comporta como un
/// <see cref="Database"/> (conexiones de vida corta). Si se corrompe (SQLITE_CORRUPT / SQLITE_NOTADB al abrir, contar,
/// escanear o buscar) quien lo detecta llama a <see cref="ReportCorruption"/>: el índice pasa a "no disponible" (las
/// búsquedas devuelven cero archivos, sin excepción), el indexador (suscripto a <see cref="RecoveryRequested"/>)
/// cierra sus conexiones y llama a <see cref="Recover"/>, que borra files.db, -wal y -shm y la deja lista para reindexar.
/// Una sola recuperación por corrupción y por sesión: si vuelve a fallar, el índice queda desactivado hasta el próximo
/// arranque o hasta un "Reindexar" (<see cref="RecoveryReason.Requested"/>). Nada de reintentos en bucle.
/// </summary>
public sealed class FilesDatabase : IDisposable
{
    private static readonly TimeSpan DefaultCloseWait = TimeSpan.FromSeconds(10);
    private const int DeleteAttempts = 5;

    private readonly string _path;
    private readonly Action<string>? _log;
    private readonly TimeSpan _closeWait;
    private readonly object _gate = new();
    private Database _inner;
    private int _open;              // conexiones vivas pedidas con Open() (el ancla de HoldOpen no cuenta)
    private bool _recovering;       // recuperación pedida o en curso: Open() rechaza
    private bool _disabled;
    private int _corruptionResets;
    private bool _holdRequested;
    private bool _disposed;

    public FilesDatabase(string path, Action<string>? log = null, TimeSpan? closeWait = null)
    {
        _path = path;
        _log = log;
        _closeWait = closeWait ?? DefaultCloseWait;
        _inner = new Database(path, Migrations.Files);
    }

    public string Path => _path;

    /// <summary>Desactivado hasta el próximo arranque (o un "Reindexar") por corrupción repetida o archivos imborrables.</summary>
    public bool IsDisabled { get { lock (_gate) return _disabled; } }

    /// <summary>Hay una recuperación pedida y todavía no hecha.</summary>
    public bool RecoveryPending { get { lock (_gate) return _recovering; } }

    /// <summary>
    /// Corrupción detectada (o índice desactivado): el indexador debe soltar sus conexiones y llamar a
    /// <see cref="Recover"/> (o parar si <see cref="IsDisabled"/>). Se dispara fuera de los locks; no bloquear.
    /// </summary>
    public event Action? RecoveryRequested;

    /// <summary>Mantiene una conexión ociosa abierta (ver <see cref="Database.HoldOpen"/>); se suelta en cada recuperación.</summary>
    public void HoldOpen()
    {
        Exception? failure = null;
        lock (_gate)
        {
            _holdRequested = true;
            if (_disposed || _disabled || _recovering) return;
            try { _inner.HoldOpen(); }
            catch (SqliteException ex) when (Database.IsCorruption(ex)) { failure = ex; }
        }
        if (failure is not null) ReportCorruption(failure);
    }

    /// <summary>Conexión nueva con los PRAGMAs aplicados; el llamador la dispone. Lanza <see cref="IndexUnavailableException"/> si no hay índice.</summary>
    public SqliteConnection Open()
    {
        Database inner;
        lock (_gate)
        {
            if (_disposed || _disabled || _recovering) throw new IndexUnavailableException();
            inner = _inner;
            _open++;
        }
        SqliteConnection conn;
        try { conn = inner.Open(); }
        catch { Released(); throw; }

        int released = 0;
        conn.StateChange += (_, e) =>
        {
            if (e.CurrentState == System.Data.ConnectionState.Closed && Interlocked.Exchange(ref released, 1) == 0) Released();
        };
        return conn;
    }

    private void Released()
    {
        lock (_gate)
        {
            _open--;
            Monitor.PulseAll(_gate);
        }
    }

    /// <summary>
    /// Informa una corrupción de files.db. Idempotente mientras haya una recuperación pendiente o el índice esté
    /// desactivado (una sola línea de log por evento). La primera vez agenda la recuperación; la segunda desactiva.
    /// </summary>
    public void ReportCorruption(Exception ex)
    {
        bool disabledNow = false, scheduled = false;
        lock (_gate)
        {
            if (_disposed || _disabled || _recovering) return;
            if (_corruptionResets >= 1) { _disabled = true; disabledNow = true; }
            else { _recovering = true; scheduled = true; }
        }
        if (scheduled)
            Log($"files.db corrupta ({Brief(ex)}): se borra y se reindexa.");
        else if (disabledNow)
            Log($"files.db volvió a corromperse en esta sesión ({Brief(ex)}): índice de archivos desactivado hasta el próximo arranque o 'Reindexar'.");
        RecoveryRequested?.Invoke();
    }

    /// <summary>
    /// Borra files.db, -wal y -shm (espera a que se cierren las conexiones, hasta 10 s) y deja el índice disponible y
    /// vacío (se recrea al abrir). Lo llama el indexador, ya sin conexiones propias abiertas. Devuelve false (y deja el
    /// índice desactivado) si no se pudo.
    /// </summary>
    public bool Recover(RecoveryReason reason)
    {
        Database old;
        lock (_gate)
        {
            if (_disposed) return false;
            if (reason == RecoveryReason.Requested) { _disabled = false; _corruptionResets = 0; }
            else if (_disabled) return false;
            _recovering = true;

            var deadline = DateTime.UtcNow + _closeWait;
            while (_open > 0)
            {
                var left = deadline - DateTime.UtcNow;
                if (left <= TimeSpan.Zero) break;
                Monitor.Wait(_gate, left);
            }
            if (_open > 0)
            {
                _recovering = false;
                _disabled = true;
                Log("files.db: no se pudieron cerrar las conexiones a tiempo; índice de archivos desactivado hasta el próximo arranque o 'Reindexar'.");
                return false;
            }
            old = _inner;
        }

        // Nadie puede abrir (_recovering) y no queda nadie abierto: se borra sin el lock.
        old.Dispose(); // suelta el ancla de HoldOpen
        try
        {
            DeleteWithRetry(_path);
            DeleteWithRetry(_path + "-wal");
            DeleteWithRetry(_path + "-shm");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            lock (_gate) { _recovering = false; _disabled = true; _inner = new Database(_path, Migrations.Files); }
            Log($"files.db: no se pudo borrar ({ex.Message}); índice de archivos desactivado hasta el próximo arranque o 'Reindexar'.");
            return false;
        }

        var fresh = new Database(_path, Migrations.Files);
        bool hold;
        lock (_gate)
        {
            _inner = fresh;
            if (reason == RecoveryReason.Corruption) _corruptionResets++;
            _recovering = false;
            hold = _holdRequested && !_disposed;
        }
        if (hold)
        {
            try { fresh.HoldOpen(); }
            catch (SqliteException ex) when (Database.IsCorruption(ex)) { ReportCorruption(ex); }
        }
        return true;
    }

    private static void DeleteWithRetry(string path)
    {
        for (int i = 1; ; i++)
        {
            try
            {
                if (File.Exists(path)) File.Delete(path);
                return;
            }
            catch (Exception ex) when (i < DeleteAttempts && ex is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(100); // antivirus o indexador de Windows con el archivo tomado un instante
            }
        }
    }

    private void Log(string line)
    {
        try { _log?.Invoke(line); }
        catch { /* el log no puede romper el índice */ }
    }

    private static string Brief(Exception ex)
    {
        string m = ex.Message.ReplaceLineEndings(" ");
        return m.Length <= 100 ? m : m[..100] + "…";
    }

    public void Dispose()
    {
        Database inner;
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            inner = _inner;
            Monitor.PulseAll(_gate);
        }
        inner.Dispose();
    }
}
