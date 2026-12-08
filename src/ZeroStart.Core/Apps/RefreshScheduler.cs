namespace ZeroStart.Core.Apps;

/// <summary>Temporizador de un solo disparo que se puede rearmar (inyectable para tests).</summary>
public interface IOneShotTimer : IDisposable
{
    /// <summary>Programa el disparo a <paramref name="due"/> desde ahora; reemplaza cualquier disparo pendiente.</summary>
    void Arm(TimeSpan due);
}

/// <summary>
/// Coordina los refrescos del catálogo de apps (puro: sin Win32, reloj y temporizador inyectables).
/// <list type="bullet">
/// <item><see cref="RefreshNow"/>: corre un refresco ya. Si hay uno en curso NO se descarta: se marca "pendiente" y
/// se corre uno más al terminar (varias peticiones durante el mismo refresco se funden en una). Nunca dos en paralelo.</item>
/// <item><see cref="Notify"/>: hubo actividad (archivos o paquetes). Refresca a los 2, 5 y 15 s del ÚLTIMO evento: el
/// primero junta la ráfaga del instalador y los otros dos cubren el atraso del shell (shell:AppsFolder tarda en
/// listar lo recién instalado). Cada evento nuevo reinicia la secuencia. Sin eventos no hay temporizador: en reposo no
/// corre nada. No se corta la secuencia cuando un refresco ve cambios: no se sabe cuántas apps esperaba el instalador.</item>
/// </list>
/// </summary>
public sealed class RefreshScheduler : IDisposable
{
    /// <summary>Segundos desde el último evento en los que se refresca.</summary>
    public static readonly TimeSpan[] DefaultOffsets = [TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(15)];

    private readonly Func<Task> _refresh;
    private readonly Action<Exception>? _onError;
    private readonly Func<long> _nowMs;
    private readonly TimeSpan[] _offsets;
    private readonly IOneShotTimer _timer;
    private readonly object _lock = new();
    private bool _running;
    private bool _pending;
    private TaskCompletionSource? _pendingWaiters;
    private long _lastEventMs;
    private int _stage;
    private bool _disposed;

    /// <param name="refresh">Un refresco completo. Las excepciones se informan a <paramref name="onError"/> y no cortan nada.</param>
    /// <param name="offsets">Instantes de refresco desde el último evento, crecientes. Null = 2, 5 y 15 s.</param>
    /// <param name="timerFactory">Crea el temporizador a partir del callback. Null = <see cref="System.Threading.Timer"/>.</param>
    /// <param name="nowMs">Reloj monotónico en ms. Null = <see cref="Environment.TickCount64"/>.</param>
    public RefreshScheduler(Func<Task> refresh, Action<Exception>? onError = null, TimeSpan[]? offsets = null,
        Func<Action, IOneShotTimer>? timerFactory = null, Func<long>? nowMs = null)
    {
        _refresh = refresh;
        _onError = onError;
        _offsets = offsets is { Length: > 0 } ? offsets : DefaultOffsets;
        _nowMs = nowMs ?? (() => Environment.TickCount64);
        _timer = (timerFactory ?? (cb => new ThreadingTimer(cb)))(OnTimer);
    }

    /// <summary>Hay un refresco corriendo.</summary>
    public bool IsRunning { get { lock (_lock) return _running; } }

    /// <summary>Hay un refresco extra encolado (pedido mientras otro corría).</summary>
    public bool HasPending { get { lock (_lock) return _pending; } }

    /// <summary>
    /// Pide un refresco ahora. Si ya hay uno en curso, encola uno más. El Task se completa cuando termina el
    /// refresco que cubre este pedido (el actual si estaba libre, o el pendiente que lo sigue).
    /// </summary>
    public Task RefreshNow()
    {
        lock (_lock)
        {
            if (_disposed) return Task.CompletedTask;
            if (_running)
            {
                _pending = true;
                return (_pendingWaiters ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)).Task;
            }
            _running = true;
        }
        return RunLoopAsync();
    }

    /// <summary>Hubo actividad que puede haber cambiado el catálogo: reinicia la secuencia 2 s / 5 s / 15 s.</summary>
    public void Notify()
    {
        lock (_lock)
        {
            if (_disposed) return;
            _lastEventMs = _nowMs();
            _stage = 0;
            ArmLocked();
        }
    }

    private void ArmLocked()
    {
        long due = _lastEventMs + (long)_offsets[_stage].TotalMilliseconds - _nowMs();
        try { _timer.Arm(TimeSpan.FromMilliseconds(Math.Max(0, due))); }
        catch (ObjectDisposedException) { }
    }

    private void OnTimer()
    {
        lock (_lock)
        {
            if (_disposed) return;
            if (++_stage < _offsets.Length) ArmLocked(); // siguiente reintento (si no hay más eventos que lo reinicien)
        }
        _ = RefreshNow();
    }

    private async Task RunLoopAsync()
    {
        TaskCompletionSource? current = null;
        while (true)
        {
            try { await _refresh().ConfigureAwait(false); }
            catch (Exception ex) { _onError?.Invoke(ex); }
            current?.TrySetResult();
            lock (_lock)
            {
                if (!_pending || _disposed) { _running = false; return; }
                _pending = false;
                current = _pendingWaiters;
                _pendingWaiters = null;
            }
        }
    }

    public void Dispose()
    {
        TaskCompletionSource? waiters;
        lock (_lock)
        {
            if (_disposed) return;
            _disposed = true;
            waiters = _pendingWaiters;
            _pendingWaiters = null;
            _pending = false;
        }
        _timer.Dispose();
        waiters?.TrySetResult();
    }

    private sealed class ThreadingTimer : IOneShotTimer
    {
        private readonly Timer _t;
        public ThreadingTimer(Action callback) => _t = new Timer(_ => callback(), null, Timeout.Infinite, Timeout.Infinite);
        public void Arm(TimeSpan due) => _t.Change(due, Timeout.InfiniteTimeSpan);
        public void Dispose() => _t.Dispose();
    }
}
