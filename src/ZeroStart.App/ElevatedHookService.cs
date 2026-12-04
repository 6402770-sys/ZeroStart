using System.Windows.Threading;
using ZeroStart.Core.Settings;
using ZeroStart.Platform.Input;

namespace ZeroStart.App;

/// <summary>
/// Política del ayudante elevado de la tecla Windows (ver ElevatedHookConnection): decide cuándo escuchar según los settings
/// (<c>ElevatedHook && WinKeyEnabled && CanUse</c>), arranca el ayudante con su tarea y es el único que escribe
/// <c>KeyboardHook.WinKeyEnabled</c>: con el ayudante conectado el hook propio se apaga (el del ayudante ve todas las ventanas)
/// para que el toque no se dispare dos veces. Si el pipe se rompe, se restaura y se reintenta arrancar el ayudante una sola vez por sesión.
/// </summary>
public sealed class ElevatedHookService(SettingsStore store, Dispatcher dispatcher) : IDisposable
{
    private static readonly TimeSpan ConnectCheckDelay = TimeSpan.FromSeconds(8);

    private KeyboardHook? _hook;
    private Action? _toggle;
    private ElevatedHookConnection? _conn;
    private bool _retried;
    private bool _disposed;

    /// <summary>Cambia el estado mostrado (conectado / versión distinta). Siempre en el hilo UI.</summary>
    public event Action? StateChanged;

    public bool Connected => _conn?.Connected == true;
    public bool VersionMismatch => _conn?.HelperVersionMismatch == true;

    /// <summary>Se llama una vez desde App.StartInput, en el hilo UI. <paramref name="toggle"/> es seguro de invocar desde cualquier hilo.</summary>
    public void Attach(KeyboardHook hook, Action toggle)
    {
        _hook = hook;
        _toggle = toggle;
        store.Changed += _ => { ApplyWinKey(); dispatcher.BeginInvoke(Apply); }; // la tecla Win se actualiza ya; la conexión, en el hilo UI
        Apply();
    }

    /// <summary>Reconcilia la conexión y el hook propio con los settings actuales (hilo UI).</summary>
    public void Apply()
    {
        if (_disposed || _hook is null) return;
        var g = store.Current.General;
        bool desired = g.ElevatedHook && g.WinKeyEnabled && (_conn is not null || ElevatedHookInstaller.CanUse());
        if (desired && _conn is null)
        {
            var conn = default(ElevatedHookConnection);
            conn = new ElevatedHookConnection(() => _toggle!(), (connected, mismatch) => OnState(conn!, connected, mismatch));
            _conn = conn;
            conn.Start();
            StartHelperInBackground();
            ScheduleConnectCheck(conn);
        }
        else if (!desired && _conn is not null)
        {
            var old = _conn;
            _conn = null;
            old.Dispose(); // el ayudante detecta el cierre y sale
            StateChanged?.Invoke();
        }
        ApplyWinKey();
    }

    /// <summary>El hook propio de Win queda apagado mientras el ayudante está conectado. Seguro desde cualquier hilo.</summary>
    private void ApplyWinKey()
    {
        var hook = _hook;
        if (hook is null) return;
        hook.WinKeyEnabled = store.Current.General.WinKeyEnabled && _conn?.Connected != true;
    }

    // Hilo del pool (la conexión llama con el servidor ya conectado pero ANTES de contestar "go").
    private void OnState(ElevatedHookConnection source, bool connected, bool mismatch)
    {
        if (!ReferenceEquals(source, _conn)) return; // conexión vieja ya cerrada
        ApplyWinKey();
        dispatcher.BeginInvoke(() => AfterStateChanged(source, connected));
    }

    private void AfterStateChanged(ElevatedHookConnection source, bool connected)
    {
        if (_disposed || !ReferenceEquals(source, _conn)) return;
        ApplyWinKey(); // por si Apply (hilo UI) y la conexión (pool) se cruzaron
        if (!connected) RetryHelperOnce();
        StateChanged?.Invoke();
    }

    /// <summary>Vuelve a arrancar el ayudante, una sola vez por sesión (sin bucles), si el setting sigue activo.</summary>
    private void RetryHelperOnce()
    {
        if (_retried || !store.Current.General.ElevatedHook || !store.Current.General.WinKeyEnabled) return;
        _retried = true;
        StartHelperInBackground();
    }

    /// <summary>
    /// Una sola vez tras el arranque: si el ayudante no se conectó (p. ej. el anterior seguía cerrándose tras un reinicio de la app y
    /// la tarea "ya estaba en ejecución"), se intenta de nuevo. Es un temporizador de un disparo, no polling.
    /// </summary>
    private void ScheduleConnectCheck(ElevatedHookConnection conn)
        => _ = Task.Delay(ConnectCheckDelay).ContinueWith(_ => dispatcher.BeginInvoke(() =>
        {
            if (!_disposed && ReferenceEquals(conn, _conn) && !conn.Connected) RetryHelperOnce();
        }), TaskScheduler.Default);

    /// <summary>
    /// Arranca el ayudante. Si la tarea no existe (se desinstaló ZeroStart conservando los datos, o se borró a mano) la opción se
    /// apaga sola, para que el interruptor no diga "prendido" sin ayudante; prenderla de nuevo lo reinstala.
    /// </summary>
    private void StartHelperInBackground() => Task.Run(() =>
    {
        if (ElevatedHookInstaller.StartHelper() || ElevatedHookInstaller.IsInstalled()) return;
        dispatcher.BeginInvoke(() =>
        {
            if (!_disposed && store.Current.General.ElevatedHook)
                store.Update(s => s with { General = s.General with { ElevatedHook = false } });
        });
    });

    public void Dispose()
    {
        _disposed = true;
        var c = _conn;
        _conn = null;
        c?.Dispose();
        _hook = null;
    }
}
