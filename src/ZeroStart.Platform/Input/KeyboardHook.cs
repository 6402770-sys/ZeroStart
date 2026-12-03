using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.WindowsAndMessaging;
using ZeroStart.Core.Input;

namespace ZeroStart.Platform.Input;

/// <summary>
/// Hook WH_KEYBOARD_LL que detecta el toque solitario de la tecla Windows.
/// Se instala en el <see cref="HookThread"/>. El callback no bloquea ni asigna memoria por tecla:
/// consulta la máquina de estados, y si hubo toque inyecta la tecla máscara y avisa con el Action.
/// </summary>
public sealed unsafe class KeyboardHook : IDisposable
{
    /// <summary>Marca ("ZSTR") en dwExtraInfo para reconocer nuestros propios eventos inyectados.</summary>
    public const nuint InjectedMarker = 0x5A53_5452;

    private const ushort VkMask = 0xE8; // tecla sin asignar: rompe el gesto "Win solo" para el Inicio de Windows

    // Un solo hook por proceso: el callback es una función estática no administrada (sin delegate que el GC pueda mover).
    private static KeyboardHook? s_active;

    private readonly HookThread _thread;
    private readonly WinTapStateMachine _machine;
    private readonly Action _onWinTap;
    private HHOOK _hook;
    private volatile IKeyEventSink? _keySink;
    private volatile bool _disposed;

    /// <param name="onWinTap">Se invoca en el hilo del hook al soltar un toque solitario de Win. DEBE ser no bloqueante (p. ej. Dispatcher.BeginInvoke).</param>
    public KeyboardHook(HookThread thread, WinTapStateMachine machine, Action onWinTap)
    {
        _thread = thread;
        _machine = machine;
        _onWinTap = onWinTap;
        thread.AddShutdownAction(Unhook);
    }

    public bool WinKeyEnabled
    {
        get => _machine.Enabled;
        set => _machine.Enabled = value;
    }

    /// <summary>Destino opcional de los eventos crudos (lo setea el SnippetExpander; null = desactivado).</summary>
    internal IKeyEventSink? KeySink
    {
        get => _keySink;
        set => _keySink = value;
    }

    /// <summary>Instala el hook en el hilo dedicado. Devuelve false si Windows lo rechaza.</summary>
    public bool Start() => _thread.Invoke(Install);

    private bool Install()
    {
        if (!_hook.IsNull) return true;
        s_active = this;
        var module = PInvoke.GetModuleHandle(default(PCWSTR));
        _hook = PInvoke.SetWindowsHookEx(WINDOWS_HOOK_ID.WH_KEYBOARD_LL, &HookProc, new HINSTANCE(module.Value), 0);
        if (_hook.IsNull) s_active = null;
        return !_hook.IsNull;
    }

    private void Unhook()
    {
        if (_hook.IsNull) return;
        PInvoke.UnhookWindowsHookEx(_hook);
        _hook = default;
        if (ReferenceEquals(s_active, this)) s_active = null;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static LRESULT HookProc(int nCode, WPARAM wParam, LPARAM lParam)
    {
        var self = s_active;
        if (nCode >= 0 && self is not null)
        {
            try
            {
                var k = (KBDLLHOOKSTRUCT*)lParam.Value;
                self.Handle(k);
            }
            catch
            {
                // Nunca propagar excepciones al sistema desde el callback.
            }
        }
        return PInvoke.CallNextHookEx(default, nCode, wParam, lParam);
    }

    private void Handle(KBDLLHOOKSTRUCT* k)
    {
        bool isDown = (k->flags & KBDLLHOOKSTRUCT_FLAGS.LLKHF_UP) == 0;
        bool own = (k->flags & KBDLLHOOKSTRUCT_FLAGS.LLKHF_INJECTED) != 0 && k->dwExtraInfo == InjectedMarker;

        // Autoexpansión de snippets: con sink activo solo se copia un struct a una cola sin locks y se señaliza.
        // Con sink null (AutoExpand apagado o sin snippets) el costo es una lectura de un campo.
        var sink = _keySink;
        if (sink is not null && !own)
            sink.OnKey(new KeyEvent((ushort)k->vkCode, (ushort)k->scanCode, (uint)k->flags, k->time, isDown));

        var action = _machine.OnKey((ushort)k->vkCode, isDown, own, k->time, out bool fired);
        if (action == WinTapAction.PassAndInjectMask)
            InjectMask(); // antes de devolver el control: Windows ve una tecla no-Win entre el Win-down y el Win-up

        if (fired) _onWinTap();
    }

    private static void InjectMask()
    {
        INPUT* inputs = stackalloc INPUT[2];
        for (int i = 0; i < 2; i++)
        {
            inputs[i] = default;
            inputs[i].type = INPUT_TYPE.INPUT_KEYBOARD;
            inputs[i].ki.wVk = (VIRTUAL_KEY)VkMask;
            inputs[i].ki.dwExtraInfo = InjectedMarker;
            inputs[i].ki.dwFlags = i == 0 ? 0 : KEYBD_EVENT_FLAGS.KEYEVENTF_KEYUP;
        }
        PInvoke.SendInput(2, inputs, sizeof(INPUT));
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _thread.Invoke(() => { Unhook(); return true; });
    }
}
