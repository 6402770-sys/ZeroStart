namespace ZeroStart.Core.Input;

/// <summary>Qué hacer con el evento de teclado actual.</summary>
public enum WinTapAction
{
    /// <summary>Dejar pasar el evento sin tocarlo.</summary>
    Pass,

    /// <summary>
    /// Win-up de un toque solitario (implica que el toque se disparó): para que Windows no abra su menú Inicio, el hook
    /// suprime el Win-up físico e inyecta en un solo lote una tecla "máscara" y un Win-up propio. Así la máscara llega
    /// siempre antes que el Win-up, aunque la app en primer plano demore la entrada. Si la inyección falla, el Win-up
    /// físico pasa igual (nunca queda Win apretado).
    /// </summary>
    ReplayWithMask,
}

/// <summary>
/// Detecta el toque solitario de la tecla Windows (presionar y soltar sin otra tecla en medio).
/// Lógica pura, sin Win32 y sin asignaciones: se llama por cada tecla desde el hook de bajo nivel.
/// Solo se usa desde un hilo (el del hook).
/// </summary>
public sealed class WinTapStateMachine
{
    public const ushort VkLWin = 0x5B;
    public const ushort VkRWin = 0x5C;

    private bool _lWinDown;
    private bool _rWinDown;
    private bool _combo;
    private uint _lastWinTime;

    /// <summary>Mayor que el retardo inicial máximo de autorepetición del teclado (1 s).</summary>
    public const uint StaleWinMs = 1500;
    private volatile bool _enabled = true;

    /// <summary>Si es false todo pasa sin disparar y el estado interno se reinicia.</summary>
    public bool Enabled
    {
        get => _enabled;
        set => _enabled = value;
    }

    /// <summary>Procesa un evento. <paramref name="fired"/> es true cuando el toque solitario se completó.</summary>
    public WinTapAction OnKey(ushort vk, bool isDown, bool isOwnInjected, out bool fired)
        => OnKey(vk, isDown, isOwnInjected, 0, out fired);

    /// <summary>
    /// Igual que el otro overload, con el timestamp del evento (ms, KBDLLHOOKSTRUCT.time; 0 = desconocido).
    /// Si un Win figura apretado pero no hubo eventos de Win por más de <see cref="StaleWinMs"/>, el key-up se
    /// perdió (p. ej. Win+L: el soltar ocurre en el escritorio seguro) y el nuevo key-down arranca un gesto limpio.
    /// </summary>
    public WinTapAction OnKey(ushort vk, bool isDown, bool isOwnInjected, uint timeMs, out bool fired)
    {
        fired = false;

        if (isOwnInjected) return WinTapAction.Pass;

        if (!_enabled)
        {
            _lWinDown = _rWinDown = _combo = false;
            return WinTapAction.Pass;
        }

        if (vk == VkLWin || vk == VkRWin)
        {
            bool stale = timeMs != 0 && _lastWinTime != 0 && unchecked(timeMs - _lastWinTime) > StaleWinMs;
            if (timeMs != 0) _lastWinTime = timeMs;
            if (isDown)
            {
                if (stale) _lWinDown = _rWinDown = false;
                // Primer Win que baja (no repetición ni segundo Win): arranca un gesto limpio.
                if (!_lWinDown && !_rWinDown) _combo = false;
                if (vk == VkLWin) _lWinDown = true; else _rWinDown = true;
                return WinTapAction.Pass;
            }

            bool wasDown = vk == VkLWin ? _lWinDown : _rWinDown;
            if (vk == VkLWin) _lWinDown = false; else _rWinDown = false;
            if (!wasDown || _lWinDown || _rWinDown) return WinTapAction.Pass;

            bool tap = !_combo;
            _combo = false;
            if (!tap) return WinTapAction.Pass;

            fired = true;
            return WinTapAction.ReplayWithMask;
        }

        if (isDown && (_lWinDown || _rWinDown)) _combo = true;
        return WinTapAction.Pass;
    }
}
