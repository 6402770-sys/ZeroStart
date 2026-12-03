namespace ZeroStart.Core.Files;

[Flags]
public enum PauseReason
{
    None = 0,
    /// <summary>El launcher está visible.</summary>
    Launcher = 1,
    /// <summary>Batería por debajo del 20 %.</summary>
    Battery = 2,
    Other = 4,
}

/// <summary>
/// Compuerta de pausa del indexador. El hilo de indexado espera en <see cref="WaitIfPaused"/> entre lotes
/// (ManualResetEventSlim: bloquea sin polling). Cada motivo de pausa es independiente: la compuerta abre cuando
/// no queda ninguno, así que "launcher oculto" no reanuda si la batería sigue baja.
/// </summary>
public sealed class IndexerGate : IDisposable
{
    private readonly ManualResetEventSlim _open = new(true);
    private readonly object _lock = new();
    private PauseReason _reasons;
    private bool _disposed;

    public bool IsPaused { get { lock (_lock) return _reasons != PauseReason.None; } }

    /// <summary>Se dispara (en el hilo que llama a Pause/Resume) cuando la compuerta cierra o abre.</summary>
    public event Action<bool>? PausedChanged;

    public void Pause(PauseReason reason = PauseReason.Launcher) => Set(reason, paused: true);

    public void Resume(PauseReason reason = PauseReason.Launcher) => Set(reason, paused: false);

    private void Set(PauseReason reason, bool paused)
    {
        bool changed;
        bool nowPaused;
        lock (_lock)
        {
            if (_disposed) return;
            bool before = _reasons != PauseReason.None;
            _reasons = paused ? _reasons | reason : _reasons & ~reason;
            nowPaused = _reasons != PauseReason.None;
            changed = before != nowPaused;
            if (changed)
            {
                if (nowPaused) _open.Reset(); else _open.Set();
            }
        }
        if (changed) PausedChanged?.Invoke(nowPaused);
    }

    /// <summary>Bloquea mientras la compuerta esté cerrada. Retorna enseguida si está abierta.</summary>
    /// <exception cref="OperationCanceledException">Si <paramref name="ct"/> se cancela mientras espera.</exception>
    public void WaitIfPaused(CancellationToken ct)
    {
        if (_open.IsSet) { ct.ThrowIfCancellationRequested(); return; }
        _open.Wait(ct);
    }

    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed) return;
            _disposed = true;
            _open.Set(); // despierta a cualquiera bloqueado
        }
    }
}
