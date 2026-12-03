using System.Diagnostics;
using System.IO;
using System.Windows.Media;
using ZeroStart.Core;

namespace ZeroStart.App;

/// <summary>
/// Mediciones opt-in: con ZS_PERF=1 escribe en %LOCALAPPDATA%\ZeroStart\perf.log. Sin la variable, todo es un
/// chequeo de un bool estático (sin timers, hooks ni E/S).
/// </summary>
public static class PerfLog
{
    public static readonly bool Enabled = Environment.GetEnvironmentVariable("ZS_PERF") == "1";

    private static long _start;
    private static bool _waiting;

    /// <summary>Marca el instante en que llegó la orden de mostrar (pipe, hotkey o Win).</summary>
    public static void MarkShowRequest()
    {
        if (Enabled) Interlocked.Exchange(ref _start, Stopwatch.GetTimestamp());
    }

    /// <summary>Después de Show(): registra el tiempo hasta el primer frame renderizado (hilo UI).</summary>
    public static void LogFirstRender(string label)
    {
        if (!Enabled || _waiting) return;
        long start = Interlocked.Read(ref _start);
        if (start == 0) start = Stopwatch.GetTimestamp();
        _waiting = true;
        EventHandler? handler = null;
        handler = (_, _) =>
        {
            CompositionTarget.Rendering -= handler;
            _waiting = false;
            Write($"{label} first-render {Stopwatch.GetElapsedTime(start).TotalMilliseconds:F1} ms");
            Interlocked.Exchange(ref _start, 0);
        };
        CompositionTarget.Rendering += handler;
    }

    public static void Write(string line)
    {
        if (!Enabled) return;
        try { File.AppendAllText(Path.Combine(AppPaths.Root, "perf.log"), $"{DateTime.Now:HH:mm:ss.fff} {line}{Environment.NewLine}"); }
        catch { /* medición: ignorar */ }
    }
}
