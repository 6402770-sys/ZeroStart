using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using ZeroStart.Core.Windowing;

namespace ZeroStart.App;

/// <summary>
/// Cliente del pipe "ZeroBar.Control" de ZeroBar (SPEC §Integración con ZeroBar): pregunta dónde anclar la launcher cuando no la abre
/// el botón Zero (tecla Windows, atajo, pipe "show"), para que quede en el mismo lugar. Sin timers ni polling: solo cuando se pide
/// mostrar, y como mucho <see cref="Budget"/> en total. Nunca lanza; cualquier falla equivale a "sin anclaje".
/// </summary>
public static class ZeroBarClient
{
    /// <summary>Tope total de la consulta (conectar + escribir + leer). Pasado esto, la launcher se abre sin anclaje.</summary>
    private static readonly TimeSpan Budget = TimeSpan.FromMilliseconds(50);

    /// <summary>
    /// ¿Hay un servidor del pipe de ZeroBar? Se busca por nombre en <c>\\.\pipe\</c> sin conectarse (menos de 1 ms); así, sin ZeroBar,
    /// no hay consulta asíncrona ni espera. Ante un error al listar dice que sí (la consulta tiene su propio tope).
    /// </summary>
    public static bool IsRunning()
    {
        try { return Directory.EnumerateFiles(@"\\.\pipe\", PipeCommand.ZeroBarControlPipe).Any(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return true; }
    }

    /// <summary>
    /// Escribe <c>get-start-anchor</c> y lee la respuesta. Null si no hay pipe, ZeroBar contestó <c>none</c>, la respuesta no se entiende
    /// o se pasó del tope. El tiempo y el resultado van al <see cref="PerfLog"/> (solo con ZS_PERF=1).
    /// </summary>
    public static async Task<StartAnchor?> QueryStartAnchorAsync()
    {
        long start = Stopwatch.GetTimestamp();
        string outcome = "none";
        StartAnchor? anchor = null;
        try
        {
            if (!IsRunning()) { outcome = "no-pipe"; return null; }

            using var cts = new CancellationTokenSource(Budget);
            await using var client = new NamedPipeClientStream(".", PipeCommand.ZeroBarControlPipe, PipeDirection.InOut, PipeOptions.Asynchronous);
            await client.ConnectAsync(cts.Token).ConfigureAwait(false);

            // Sin cerrar el escritor: cerraría el pipe antes de leer la respuesta.
            var writer = new StreamWriter(client) { AutoFlush = false };
            await writer.WriteLineAsync(PipeCommand.GetStartAnchor.AsMemory(), cts.Token).ConfigureAwait(false);
            await writer.FlushAsync(cts.Token).ConfigureAwait(false);

            using var reader = new StreamReader(client);
            string? line = await reader.ReadLineAsync(cts.Token).ConfigureAwait(false);
            if (PipeCommand.TryParseAnchorReply(line, out anchor)) outcome = anchor is null ? "none" : "anchor";
            else outcome = "bad-reply";
        }
        catch (OperationCanceledException) { outcome = "timeout"; anchor = null; }
        catch (Exception ex) { outcome = "error " + ex.GetType().Name; anchor = null; }
        finally
        {
            if (PerfLog.Enabled) PerfLog.Write($"zerobar-anchor {outcome} {Stopwatch.GetElapsedTime(start).TotalMilliseconds:F1} ms");
        }
        return anchor;
    }
}
