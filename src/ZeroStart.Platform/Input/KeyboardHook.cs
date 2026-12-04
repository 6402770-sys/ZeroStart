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
                if (self.Handle(k)) return new LRESULT(1); // Win-up físico suprimido: ya se inyectó máscara + Win-up propio
            }
            catch
            {
                // Nunca propagar excepciones al sistema desde el callback.
            }
        }
        return PInvoke.CallNextHookEx(default, nCode, wParam, lParam);
    }

    /// <returns>true si el evento se suprime (no llega a Windows).</returns>
    private bool Handle(KBDLLHOOKSTRUCT* k)
    {
        bool isDown = (k->flags & KBDLLHOOKSTRUCT_FLAGS.LLKHF_UP) == 0;
        bool own = (k->flags & KBDLLHOOKSTRUCT_FLAGS.LLKHF_INJECTED) != 0 && k->dwExtraInfo == InjectedMarker;

        // Autoexpansión de snippets: con sink activo solo se copia un struct a una cola sin locks y se señaliza.
        // Con sink null (AutoExpand apagado o sin snippets) el costo es una lectura de un campo.
        var sink = _keySink;
        if (sink is not null && !own)
            sink.OnKey(new KeyEvent((ushort)k->vkCode, (ushort)k->scanCode, (uint)k->flags, k->time, isDown));

        var action = _machine.OnKey((ushort)k->vkCode, isDown, own, k->time, out bool fired);
        s_lastSent = -1;
        bool swallow = action == WinTapAction.ReplayWithMask && ReplayWithMask((ushort)k->vkCode);
        if (Diagnostics) Record(k, own, action, swallow);

        if (fired) _onWinTap();
        return swallow;
    }

    // --- Diagnóstico opt-in (ZS_KEYLOG=1) ------------------------------------------------------------------------
    // El hook solo copia un struct a un arreglo fijo (sin I/O, locks ni asignaciones); el texto se arma fuera del hook.

    /// <summary>Con ZS_KEYLOG=1 se registran los últimos eventos del hook; sin la variable no cuesta nada.</summary>
    public static readonly bool Diagnostics = Environment.GetEnvironmentVariable("ZS_KEYLOG") == "1";

    private struct DiagEntry
    {
        public uint Vk, Scan, Flags, Time, ForegroundPid;
        public bool Own, Swallowed;
        public WinTapAction Action;
        public int Sent, LastError;
        public nuint ExtraInfo;
    }

    private const int DiagSize = 512;
    private static readonly DiagEntry[] s_diag = Diagnostics ? new DiagEntry[DiagSize] : [];
    private static int s_diagCount;
    private static int s_lastSent = -1, s_lastError;

    private static void Record(KBDLLHOOKSTRUCT* k, bool own, WinTapAction action, bool swallowed)
    {
        uint pid = 0;
        PInvoke.GetWindowThreadProcessId(PInvoke.GetForegroundWindow(), &pid);
        ref var e = ref s_diag[s_diagCount % DiagSize];
        e.Vk = k->vkCode;
        e.Scan = k->scanCode;
        e.Flags = (uint)k->flags;
        e.Time = k->time;
        e.ExtraInfo = k->dwExtraInfo;
        e.ForegroundPid = pid;
        e.Own = own;
        e.Action = action;
        e.Swallowed = swallowed;
        e.Sent = s_lastSent;
        e.LastError = s_lastError;
        s_diagCount++;
    }

    /// <summary>Texto de los últimos eventos registrados (fuera del hilo del hook). Vacío sin ZS_KEYLOG=1.</summary>
    public static string DiagnosticsText(Func<uint, string> processName)
    {
        if (!Diagnostics) return "";
        int count = s_diagCount, start = Math.Max(0, count - DiagSize);
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("time\tvk\tscan\tflags\textra\town\tfgPid\tfgProc\taction\tsent\tlastError\tswallowed");
        for (int i = start; i < count; i++)
        {
            var e = s_diag[i % DiagSize];
            sb.Append(e.Time).Append('\t').Append("0x").Append(e.Vk.ToString("X2")).Append('\t').Append(e.Scan).Append('\t')
              .Append("0x").Append(e.Flags.ToString("X2")).Append('\t').Append("0x").Append(((ulong)e.ExtraInfo).ToString("X")).Append('\t')
              .Append(e.Own).Append('\t').Append(e.ForegroundPid).Append('\t').Append(processName(e.ForegroundPid)).Append('\t')
              .Append(e.Action).Append('\t').Append(e.Sent).Append('\t').Append(e.LastError).Append('\t').Append(e.Swallowed).AppendLine();
        }
        return sb.ToString();
    }

    /// <summary>
    /// Inyecta máscara (down/up) y el Win-up en un solo SendInput, en ese orden: Windows ve una tecla no-Win entre el
    /// Win-down y el Win-up y no abre su Inicio. Inyectar solo la máscara y dejar pasar el Win-up físico era una carrera:
    /// con una app en primer plano que demora la entrada (launchers de juegos, overlays) el Win-up llegaba antes.
    /// Devuelve true solo si entraron los tres eventos; si no (p. ej. UIPI con una ventana elevada), el Win-up físico
    /// tiene que pasar para que Win no quede apretado.
    /// </summary>
    private static bool ReplayWithMask(ushort winVk)
    {
        INPUT* inputs = stackalloc INPUT[3];
        for (int i = 0; i < 3; i++)
        {
            inputs[i] = default;
            inputs[i].type = INPUT_TYPE.INPUT_KEYBOARD;
            inputs[i].ki.dwExtraInfo = InjectedMarker;
        }
        inputs[0].ki.wVk = (VIRTUAL_KEY)VkMask;
        inputs[1].ki.wVk = (VIRTUAL_KEY)VkMask;
        inputs[1].ki.dwFlags = KEYBD_EVENT_FLAGS.KEYEVENTF_KEYUP;
        inputs[2].ki.wVk = (VIRTUAL_KEY)winVk;
        inputs[2].ki.dwFlags = KEYBD_EVENT_FLAGS.KEYEVENTF_KEYUP | KEYBD_EVENT_FLAGS.KEYEVENTF_EXTENDEDKEY; // LWin/RWin son extendidas
        uint sent = PInvoke.SendInput(3, inputs, sizeof(INPUT));
        if (Diagnostics) { s_lastSent = (int)sent; s_lastError = Marshal.GetLastPInvokeError(); }
        return sent == 3;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _thread.Invoke(() => { Unhook(); return true; });
    }
}
