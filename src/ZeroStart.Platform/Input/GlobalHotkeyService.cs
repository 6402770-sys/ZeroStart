using Windows.Win32;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using ZeroStart.Core.Input;

namespace ZeroStart.Platform.Input;

/// <summary>
/// Atajos globales de hilo (RegisterHotKey con hWnd nulo) registrados en el <see cref="HookThread"/>.
/// El callback de cada id se invoca en ese hilo y DEBE ser no bloqueante.
/// </summary>
public sealed class GlobalHotkeyService : IDisposable, IHotkeySuspender
{
    private readonly HookThread _thread;
    private readonly Dictionary<int, Action> _callbacks = new(); // solo se toca desde el hilo del hook
    private readonly Dictionary<int, Hotkey> _hotkeys = new();   // idem: atajos deseados (registrados o suspendidos)
    private bool _suspended;                                      // idem
    private bool _disposed;

    public GlobalHotkeyService(HookThread thread)
    {
        _thread = thread;
        thread.HotkeyMessage = OnHotkey;
        thread.AddShutdownAction(UnregisterAll);
    }

    /// <summary>
    /// Registra un atajo (MOD_NOREPEAT implícito). Devuelve false si ya lo usa otra aplicación.
    /// Con los atajos suspendidos solo lo recuerda (devuelve true) y se registra al reanudar.
    /// </summary>
    public bool Register(int id, Hotkey hotkey, Action callback)
        => _thread.Invoke(() =>
        {
            if (_callbacks.ContainsKey(id)) PInvoke.UnregisterHotKey(default, id);
            _callbacks[id] = callback;
            _hotkeys[id] = hotkey;
            if (_suspended) return true;
            if (!Native(id, hotkey))
            {
                _callbacks.Remove(id);
                _hotkeys.Remove(id);
                return false;
            }
            return true;
        });

    public void Unregister(int id)
        => _thread.Invoke(() =>
        {
            if (_callbacks.Remove(id) && !_suspended) PInvoke.UnregisterHotKey(default, id);
            _hotkeys.Remove(id);
            return true;
        });

    /// <summary>Des-registra todos los atajos en el sistema pero los recuerda; <see cref="Resume"/> los vuelve a registrar.</summary>
    public void Suspend()
        => _thread.Invoke(() =>
        {
            if (_suspended) return true;
            _suspended = true;
            foreach (var id in _callbacks.Keys) PInvoke.UnregisterHotKey(default, id);
            return true;
        });

    public void Resume()
        => _thread.Invoke(() =>
        {
            if (!_suspended) return true;
            _suspended = false;
            foreach (var (id, hk) in _hotkeys.ToArray())
                if (!Native(id, hk)) { _callbacks.Remove(id); _hotkeys.Remove(id); }
            return true;
        });

    private static bool Native(int id, Hotkey hotkey)
    {
        var mods = (HOT_KEY_MODIFIERS)(int)hotkey.Modifiers | HOT_KEY_MODIFIERS.MOD_NOREPEAT;
        return PInvoke.RegisterHotKey(default, id, mods, hotkey.Vk);
    }

    private void OnHotkey(int id)
    {
        if (_callbacks.TryGetValue(id, out var cb)) cb();
    }

    private void UnregisterAll()
    {
        if (!_suspended) foreach (var id in _callbacks.Keys) PInvoke.UnregisterHotKey(default, id);
        _callbacks.Clear();
        _hotkeys.Clear();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _thread.Invoke(() => { UnregisterAll(); return true; });
    }
}
