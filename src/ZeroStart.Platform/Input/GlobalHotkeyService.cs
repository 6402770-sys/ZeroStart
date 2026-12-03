using Windows.Win32;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using ZeroStart.Core.Input;

namespace ZeroStart.Platform.Input;

/// <summary>
/// Atajos globales de hilo (RegisterHotKey con hWnd nulo) registrados en el <see cref="HookThread"/>.
/// El callback de cada id se invoca en ese hilo y DEBE ser no bloqueante.
/// </summary>
public sealed class GlobalHotkeyService : IDisposable
{
    private readonly HookThread _thread;
    private readonly Dictionary<int, Action> _callbacks = new(); // solo se toca desde el hilo del hook
    private bool _disposed;

    public GlobalHotkeyService(HookThread thread)
    {
        _thread = thread;
        thread.HotkeyMessage = OnHotkey;
        thread.AddShutdownAction(UnregisterAll);
    }

    /// <summary>Registra un atajo (MOD_NOREPEAT implícito). Devuelve false si ya lo usa otra aplicación.</summary>
    public bool Register(int id, Hotkey hotkey, Action callback)
        => _thread.Invoke(() =>
        {
            if (_callbacks.ContainsKey(id)) PInvoke.UnregisterHotKey(default, id);
            var mods = (HOT_KEY_MODIFIERS)(int)hotkey.Modifiers | HOT_KEY_MODIFIERS.MOD_NOREPEAT;
            if (!PInvoke.RegisterHotKey(default, id, mods, hotkey.Vk))
            {
                _callbacks.Remove(id);
                return false;
            }
            _callbacks[id] = callback;
            return true;
        });

    public void Unregister(int id)
        => _thread.Invoke(() =>
        {
            if (_callbacks.Remove(id)) PInvoke.UnregisterHotKey(default, id);
            return true;
        });

    private void OnHotkey(int id)
    {
        if (_callbacks.TryGetValue(id, out var cb)) cb();
    }

    private void UnregisterAll()
    {
        foreach (var id in _callbacks.Keys) PInvoke.UnregisterHotKey(default, id);
        _callbacks.Clear();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _thread.Invoke(() => { UnregisterAll(); return true; });
    }
}
