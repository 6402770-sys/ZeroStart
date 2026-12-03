using System.Diagnostics;
using System.Globalization;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Threading;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.WindowsAndMessaging;
using ZeroStart.Core.Clipboard;
using ZeroStart.Core.Settings;
using ZeroStart.Core.Snippets;
using ZeroStart.Platform.Clipboard;

namespace ZeroStart.Platform.Input;

/// <summary>
/// Autoexpansión de snippets. El callback del hook LL solo encola un <see cref="KeyEvent"/> en una cola SPSC sin
/// locks y señaliza (ver <see cref="IKeyEventSink.OnKey"/>); todo lo demás (traducción con ToUnicodeEx, buffer,
/// match, SendInput, pegado) ocurre en un hilo propio que duerme en un evento: sin timers ni polling (el único
/// timeout es el de ≤ 50 ms que espera el key-up de la última tecla de una keyword).
/// Privacidad: el buffer contiene lo que el usuario tipea; vive solo en memoria y nunca se loguea ni se persiste.
/// </summary>
public sealed unsafe class SnippetExpander : IKeyEventSink, IDisposable
{
    private const int RingSize = 1024; // potencia de 2; una tecla = 2 eventos, sobra de lejos
    private const int RingMask = RingSize - 1;
    private const int KeyUpWaitMs = 50;
    private const int PasteTimeoutMs = 3000;
    /// <summary>Si pasa más tiempo entre dos teclas, el buffer se descarta (probable clic/cambio de cursor).</summary>
    private const uint IdleResetMs = 5000;
    private const uint EsPassword = 0x20;

    private const ushort VkBack = 0x08, VkTab = 0x09, VkReturn = 0x0D, VkShift = 0x10, VkControl = 0x11, VkMenu = 0x12,
        VkCapital = 0x14, VkEscape = 0x1B, VkPrior = 0x21, VkNext = 0x22, VkEnd = 0x23, VkHome = 0x24, VkLeft = 0x25,
        VkDown = 0x28, VkInsert = 0x2D, VkDelete = 0x2E, VkLWin = 0x5B, VkRWin = 0x5C, VkF1 = 0x70, VkF24 = 0x87,
        VkLShift = 0xA0, VkRShift = 0xA1, VkLControl = 0xA2, VkRControl = 0xA3, VkLMenu = 0xA4, VkRMenu = 0xA5,
        VkProcessKey = 0xE5, VkPacket = 0xE7;

    private readonly KeyboardHook _hook;
    private readonly IPasteService _paste;
    private readonly object _applyGate = new();

    // Cola SPSC: el productor es el hilo del hook (_tail), el consumidor es el hilo del expander (_head).
    private readonly KeyEvent[] _ring = new KeyEvent[RingSize];
    private int _head;
    private int _tail;
    private volatile bool _overflow;
    // AutoResetEvent: Set es una llamada al kernel sin locks de .NET (ManualResetEventSlim.Set toma un Monitor si hay
    // alguien esperando, y el callback del hook no puede tomar locks).
    private readonly AutoResetEvent _signal = new(false);

    private Thread? _thread;
    private volatile bool _stop;
    private volatile Config? _config; // null = desactivado

    private sealed record Config(IReadOnlyList<Snippet> Snippets, HashSet<string> Excluded);

    private readonly record struct Pending(Snippet Snippet, ushort Vk, nint Hwnd, long DeadlineTicks);

    // --- Estado del hilo del expander (solo lo toca ese hilo) -----------------------------------------------------
    private Config? _seen;
    private SnippetMatcher? _matcher;
    private Pending? _pending;
    private bool _lShift, _rShift, _lCtrl, _rCtrl, _lAlt, _rAlt, _lWin, _rWin, _caps, _capsDown;
    private bool _deadPending;
    private nint _lastFg;
    private bool _fgIgnored; // ventana excluida, propia o desconocida
    private uint _lastTime;
    private readonly byte[] _keyState = new byte[256];

    public SnippetExpander(KeyboardHook hook, IPasteService paste)
    {
        _hook = hook;
        _paste = paste;
    }

    /// <summary>
    /// Aplica los settings: reconstruye la tabla de keywords y activa/desactiva el sink del hook. Seguro de llamar
    /// desde cualquier hilo (p. ej. <c>SettingsStore.Changed</c>). Sin AutoExpand o sin snippets el sink queda en
    /// null: el hook no hace nada extra.
    /// </summary>
    public void Apply(AppSettings settings)
    {
        lock (_applyGate)
        {
            if (_stop) return;
            var options = settings.SnippetOptions ?? new SnippetOptions();
            var snippets = settings.Snippets ?? [];
            if (!options.AutoExpand || snippets.Count == 0)
            {
                _hook.KeySink = null;
                _config = null;
                if (_thread is not null) _signal.Set();
                return;
            }

            var excluded = new HashSet<string>(options.ExcludedApps ?? [], StringComparer.OrdinalIgnoreCase);
            _config = new Config(snippets.ToArray(), excluded);
            if (_thread is null)
            {
                _thread = new Thread(Run) { Name = "ZeroStart.SnippetExpander", IsBackground = true };
                _thread.Start();
            }
            _hook.KeySink = this;
            _signal.Set();
        }
    }

    // --- Hilo del hook --------------------------------------------------------------------------------------------

    /// <summary>Callback LL: copia el evento a la cola y señaliza. No bloquea, no asigna, no hace I/O.</summary>
    void IKeyEventSink.OnKey(in KeyEvent e)
    {
        int tail = _tail;
        int next = (tail + 1) & RingMask;
        if (next == Volatile.Read(ref _head))
        {
            _overflow = true; // cola llena: el consumidor descarta el buffer (se perdieron teclas)
            _signal.Set();
            return;
        }
        _ring[tail] = e;
        Volatile.Write(ref _tail, next);
        _signal.Set();
    }

    // --- Hilo del expander ----------------------------------------------------------------------------------------

    private void Run()
    {
        while (!_stop)
        {
            int timeout = Timeout.Infinite;
            if (_pending is { } p)
            {
                long left = p.DeadlineTicks - Stopwatch.GetTimestamp();
                timeout = left <= 0 ? 0 : (int)Math.Min(KeyUpWaitMs, left * 1000 / Stopwatch.Frequency + 1);
            }

            _signal.WaitOne(timeout); // auto-reset: un evento posterior vuelve a señalizar
            if (_stop) break;

            try
            {
                RefreshConfig();
                DrainRing();
                if (_pending is { } pp && Stopwatch.GetTimestamp() >= pp.DeadlineTicks) FirePending();
            }
            catch
            {
                // Nada que loguear (privacidad): ante cualquier falla se descarta el buffer y se sigue.
                _pending = null;
                _matcher?.Reset();
            }
        }
    }

    private void RefreshConfig()
    {
        var cfg = _config;
        if (ReferenceEquals(cfg, _seen)) return;
        bool wasOff = _seen is null;
        _seen = cfg;
        _matcher = cfg is null ? null : new SnippetMatcher(cfg.Snippets);
        _pending = null;
        _lastFg = 0;
        _lastTime = 0;
        _deadPending = false;
        if (cfg is null) return;
        ResyncModifiers();
        if (wasOff) _caps = (PInvoke.GetKeyState(VkCapital) & 1) != 0;
    }

    private void DrainRing()
    {
        if (_overflow)
        {
            _overflow = false;
            _matcher?.Reset();
            _pending = null;
        }
        while (true)
        {
            int head = _head;
            if (head == Volatile.Read(ref _tail)) return;
            var e = _ring[head];
            Volatile.Write(ref _head, (head + 1) & RingMask);
            if (_config is null || _matcher is null) continue; // desactivado: se descartan
            Process(e);
        }
    }

    private void Process(in KeyEvent e)
    {
        var matcher = _matcher!;
        ushort vk = e.Vk;

        if (_pending is { } p)
        {
            if (!e.IsDown && vk == p.Vk) { FirePending(); return; }
            if (e.IsDown && !IsModifier(vk)) { _pending = null; matcher.Reset(); } // el texto cambió: ya no es seguro
        }

        if (IsModifier(vk)) { UpdateModifier(vk, e.IsDown); return; }
        if (!e.IsDown) { if (vk == VkCapital) _capsDown = false; return; }

        // Tecla "normal" apretada.
        if (_lastTime != 0 && unchecked(e.Time - _lastTime) > IdleResetMs) matcher.Reset();
        _lastTime = e.Time;

        bool dead = _deadPending;
        _deadPending = false;

        if (vk == VkCapital)
        {
            if (!_capsDown) { _caps = !_caps; _capsDown = true; }
            return;
        }

        var fg = PInvoke.GetForegroundWindow();
        nint fgKey = (nint)fg.Value;
        if (fgKey != _lastFg)
        {
            matcher.Reset();
            _lastFg = fgKey;
            dead = false;
            ResyncModifiers();
            _fgIgnored = fgKey == 0 || IsIgnoredWindow(fg);
        }
        if (_fgIgnored) { matcher.Reset(); return; }

        bool shift = _lShift || _rShift;
        bool ctrl = _lCtrl || _rCtrl;
        bool alt = _lAlt || _rAlt;
        bool win = _lWin || _rWin;
        bool altGr = _rAlt && ctrl && !_lAlt;
        if (win || (alt && !altGr) || (ctrl && !altGr)) { matcher.Reset(); return; }

        if (vk == VkBack) { matcher.Backspace(); return; }
        if (IsResetKey(vk)) { matcher.Reset(); return; }

        if (IsPasswordField(fg, out uint tid)) { matcher.Reset(); return; }

        Span<char> chars = stackalloc char[8];
        Array.Clear(_keyState);
        if (shift) { _keyState[VkShift] = 0x80; _keyState[_lShift ? VkLShift : VkRShift] = 0x80; }
        if (altGr)
        {
            _keyState[VkControl] = 0x80; _keyState[VkLControl] = 0x80;
            _keyState[VkMenu] = 0x80; _keyState[VkRMenu] = 0x80;
        }
        if (_caps) _keyState[VkCapital] = 1;

        var hkl = PInvoke.GetKeyboardLayout(tid);
        // 0x4: no alterar el estado de teclas muertas del sistema (el usuario podría estar componiendo un acento).
        int n;
        fixed (byte* ks = _keyState)
        fixed (char* cp = chars)
            n = PInvoke.ToUnicodeEx(vk, e.Scan, ks, new PWSTR(cp), chars.Length, 0x4, hkl);
        if (n < 0) { _deadPending = true; matcher.Reset(); return; } // tecla muerta: el próximo caracter se compone
        if (n == 0) return;                                          // sin caracter (NumLock, multimedia…)
        if (n > 1 || dead || char.IsControl(chars[0])) { matcher.Reset(); return; }

        matcher.Append(chars[0]);
        if (matcher.TryMatch(out var snippet))
        {
            long deadline = Stopwatch.GetTimestamp() + Stopwatch.Frequency * KeyUpWaitMs / 1000;
            _pending = new Pending(snippet, vk, fgKey, deadline);
        }
    }

    /// <summary>Se llama al key-up de la última tecla de la keyword (o a los 50 ms): borra la keyword y pega.</summary>
    private void FirePending()
    {
        var p = _pending!.Value;
        _pending = null;
        var matcher = _matcher!;
        matcher.Reset();

        // Si el foco se movió mientras esperábamos, no tocamos nada.
        if ((nint)PInvoke.GetForegroundWindow().Value != p.Hwnd) return;

        string text = SnippetTemplate.Expand(p.Snippet.Text, DateTime.Now, CultureInfo.CurrentCulture, ClipboardText.Read);
        int backspaces = p.Snippet.Keyword.Length;
        try
        {
            _paste.PasteTextToForegroundAsync(text, restoreOriginal: true, () => SendBackspaces(backspaces))
                .Wait(PasteTimeoutMs);
        }
        catch
        {
            // Sin loguear el texto ni la keyword.
        }
        matcher.Reset();
    }

    // --- Teclas ---------------------------------------------------------------------------------------------------

    private static bool IsModifier(ushort vk) =>
        vk is VkShift or VkControl or VkMenu or VkLShift or VkRShift or VkLControl or VkRControl or VkLMenu or VkRMenu
            or VkLWin or VkRWin;

    private void UpdateModifier(ushort vk, bool down)
    {
        switch (vk)
        {
            case VkShift or VkLShift: _lShift = down; break;
            case VkRShift: _rShift = down; break;
            case VkControl or VkLControl: _lCtrl = down; break;
            case VkRControl: _rCtrl = down; break;
            case VkMenu or VkLMenu: _lAlt = down; break;
            case VkRMenu: _rAlt = down; break;
            case VkLWin: _lWin = down; break;
            case VkRWin: _rWin = down; break;
        }
    }

    private void ResyncModifiers()
    {
        _lShift = Down(VkLShift); _rShift = Down(VkRShift);
        _lCtrl = Down(VkLControl); _rCtrl = Down(VkRControl);
        _lAlt = Down(VkLMenu); _rAlt = Down(VkRMenu);
        _lWin = Down(VkLWin); _rWin = Down(VkRWin);
        static bool Down(ushort vk) => (PInvoke.GetAsyncKeyState(vk) & 0x8000) != 0;
    }

    private static bool IsResetKey(ushort vk) =>
        vk is VkReturn or VkTab or VkEscape or VkInsert or VkDelete or VkPacket or VkProcessKey
        || (vk >= VkPrior && vk <= VkDown)   // PageUp/Down, End, Home, flechas
        || (vk >= VkF1 && vk <= VkF24);

    // --- Ventana en primer plano ---------------------------------------------------------------------------------

    /// <summary>true si la ventana pertenece a ZeroStart, a una app excluida o no se puede identificar.</summary>
    private bool IsIgnoredWindow(HWND fg)
    {
        uint pid = 0;
        PInvoke.GetWindowThreadProcessId(fg, &pid);
        if (pid == 0 || pid == (uint)Environment.ProcessId) return true; // incluye el buscador del launcher
        var excluded = _config?.Excluded;
        if (excluded is null || excluded.Count == 0) return false;
        string? exe = ExeNameOf(pid);
        return exe is not null && excluded.Contains(exe);
    }

    private static string? ExeNameOf(uint pid)
    {
        using var proc = PInvoke.OpenProcess_SafeHandle(PROCESS_ACCESS_RIGHTS.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (proc.IsInvalid) return null;
        Span<char> buf = stackalloc char[1024];
        uint size = (uint)buf.Length;
        if (!PInvoke.QueryFullProcessImageName(proc, PROCESS_NAME_FORMAT.PROCESS_NAME_WIN32, buf, ref size)) return null;
        return Path.GetFileName(new string(buf[..(int)size]));
    }

    /// <summary>Detección barata de campos de contraseña Win32 (Edit/RichEdit con ES_PASSWORD). Sin UI Automation.</summary>
    private static bool IsPasswordField(HWND fg, out uint threadId)
    {
        uint pid = 0;
        threadId = PInvoke.GetWindowThreadProcessId(fg, &pid);
        if (threadId == 0) return false;
        GUITHREADINFO info = default;
        info.cbSize = (uint)sizeof(GUITHREADINFO);
        if (!PInvoke.GetGUIThreadInfo(threadId, ref info) || info.hwndFocus.IsNull) return false;
        Span<char> cls = stackalloc char[64];
        int len = PInvoke.GetClassName(info.hwndFocus, cls);
        if (len <= 0 || cls[..len].IndexOf("edit", StringComparison.OrdinalIgnoreCase) < 0) return false;
        int style = PInvoke.GetWindowLong(info.hwndFocus, WINDOW_LONG_PTR_INDEX.GWL_STYLE);
        return ((uint)style & EsPassword) != 0;
    }

    // --- Salida ---------------------------------------------------------------------------------------------------

    /// <summary>N backspaces marcados con <see cref="KeyboardHook.InjectedMarker"/> (el hook los ignora).</summary>
    private static void SendBackspaces(int count)
    {
        if (count <= 0) return;
        count = Math.Min(count, SnippetMatcher.Capacity);
        INPUT* inputs = stackalloc INPUT[count * 2];
        for (int i = 0; i < count * 2; i++)
        {
            inputs[i] = default;
            inputs[i].type = INPUT_TYPE.INPUT_KEYBOARD;
            inputs[i].ki.wVk = VIRTUAL_KEY.VK_BACK;
            inputs[i].ki.dwExtraInfo = KeyboardHook.InjectedMarker;
            inputs[i].ki.dwFlags = (i & 1) == 0 ? 0 : KEYBD_EVENT_FLAGS.KEYEVENTF_KEYUP;
        }
        PInvoke.SendInput((uint)(count * 2), inputs, sizeof(INPUT));
    }

    public void Dispose()
    {
        Thread? t;
        lock (_applyGate)
        {
            if (_stop) return;
            _stop = true;
            _hook.KeySink = null;
            _config = null;
            t = _thread;
        }
        _signal.Set();
        if (t is not null && t.IsAlive && Environment.CurrentManagedThreadId != t.ManagedThreadId) t.Join(1500);
    }
}
