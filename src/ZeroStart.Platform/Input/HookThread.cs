using System.Collections.Concurrent;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace ZeroStart.Platform.Input;

/// <summary>
/// Hilo dedicado (en segundo plano, prioridad AboveNormal) con su propio bucle GetMessage.
/// Aloja el hook de teclado de bajo nivel y los atajos globales de hilo (RegisterHotKey con hWnd nulo).
/// Sin polling: el hilo duerme en GetMessage hasta que llega una tecla, un WM_HOTKEY o una tarea encolada.
/// </summary>
public sealed class HookThread : IDisposable
{
    private readonly ConcurrentQueue<Action> _work = new();
    private readonly ManualResetEventSlim _ready = new(false);
    private Thread? _thread;
    private uint _threadId;
    private volatile bool _running;
    private Action? _onShutdown;

    /// <summary>Se invoca EN el hilo del hook con el id del atajo. Debe ser no bloqueante.</summary>
    public Action<int>? HotkeyMessage { get; set; }

    internal bool IsOnThread => Environment.CurrentManagedThreadId == _thread?.ManagedThreadId;

    /// <summary>Acciones que se ejecutan en el hilo al terminar el bucle (desinstalar hook, quitar atajos).</summary>
    internal void AddShutdownAction(Action a)
    {
        lock (_work) _onShutdown += a;
    }

    public void Start()
    {
        if (_thread is not null) return;
        _running = true;
        _thread = new Thread(Run)
        {
            Name = "ZeroStart.HookThread",
            IsBackground = true,
            Priority = ThreadPriority.AboveNormal,
        };
        _thread.Start();
        _ready.Wait();
    }

    /// <summary>Encola una acción para el hilo del hook y no espera.</summary>
    internal bool Post(Action action)
    {
        if (!_running) return false;
        _work.Enqueue(action);
        return PInvoke.PostThreadMessage(_threadId, PInvoke.WM_APP, default, default);
    }

    /// <summary>Ejecuta una función en el hilo del hook y espera el resultado (nunca llamar desde ese hilo).</summary>
    internal bool Invoke(Func<bool> func, int timeoutMs = 2000)
    {
        if (IsOnThread) return func();
        bool result = false;
        using var done = new ManualResetEventSlim(false);
        bool posted = Post(() =>
        {
            try { result = func(); }
            finally { done.Set(); }
        });
        return posted && done.Wait(timeoutMs) && result;
    }

    private unsafe void Run()
    {
        // PeekMessage crea la cola de mensajes del hilo antes de que alguien le haga PostThreadMessage.
        MSG msg;
        PInvoke.PeekMessage(&msg, default, 0, 0, PEEK_MESSAGE_REMOVE_TYPE.PM_NOREMOVE);
        _threadId = PInvoke.GetCurrentThreadId();
        _ready.Set();

        try
        {
            while (PInvoke.GetMessage(&msg, default, 0, 0).Value > 0)
            {
                if (msg.message == PInvoke.WM_APP) DrainWork();
                else if (msg.message == PInvoke.WM_HOTKEY) HotkeyMessage?.Invoke((int)msg.wParam.Value);
            }
        }
        finally
        {
            _running = false;
            DrainWork();
            Action? shutdown;
            lock (_work) { shutdown = _onShutdown; _onShutdown = null; }
            try { shutdown?.Invoke(); } catch { /* cierre: nada que hacer */ }
        }
    }

    private void DrainWork()
    {
        while (_work.TryDequeue(out var a))
        {
            try { a(); } catch { /* una tarea defectuosa no debe matar el bucle */ }
        }
    }

    /// <summary>Pide WM_QUIT al hilo y espera a que termine (desinstala hook y atajos).</summary>
    public void Stop()
    {
        var t = _thread;
        if (t is null) return;
        _thread = null;
        if (t.IsAlive)
        {
            PInvoke.PostThreadMessage(_threadId, PInvoke.WM_QUIT, default, default);
            t.Join(2000);
        }
    }

    public void Dispose() => Stop();
}
