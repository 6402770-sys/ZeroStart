using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using ZeroStart.Core.Windowing;
using ZeroStart.Platform.Input;

namespace ZeroStart.App;

/// <summary>
/// Canal entre instancias: "show" (una segunda ejecución muestra la launcher de la que ya corre) y "quit" (el instalador y el
/// desinstalador cierran la app de forma ordenada con <c>ZeroStart.exe --quit</c>). Servidor asíncrono sin polling: espera con await.
/// Sin tipos de WPF: lo usa también <see cref="Program"/> antes de cargar WPF.
/// </summary>
public static class ShowPipe
{
    public const string Name = "ZeroStart.Show";
    public const string QuitArg = "--quit";
    private const string ShowCommand = "show";
    private const string QuitCommand = "quit";
    private static readonly TimeSpan QuitWait = TimeSpan.FromSeconds(10);

    public static bool TrySignalRunningInstance() => TrySend(ShowCommand, out _);

    /// <summary>
    /// Pide a la instancia que corre que salga y espera (máx. 10 s) a que su proceso termine, así sus archivos quedan libres.
    /// </summary>
    /// <returns>0 si no había ninguna o ya salió; 1 si no terminó a tiempo.</returns>
    public static int QuitRunningInstance()
    {
        if (!TrySend(QuitCommand, out uint pid)) return 0;
        if (pid == 0) return 0;
        try
        {
            using var p = Process.GetProcessById((int)pid);
            return p.WaitForExit(QuitWait) ? 0 : 1;
        }
        catch (ArgumentException) { return 0; } // ya terminó
    }

    private static bool TrySend(string command, out uint serverPid)
    {
        serverPid = 0;
        try
        {
            using var client = new NamedPipeClientStream(".", Name, PipeDirection.Out);
            client.Connect(1000);
            serverPid = PipeInfo.ServerProcessId(client);
            using var writer = new StreamWriter(client) { AutoFlush = true };
            writer.WriteLine(command);
            return true;
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public static async Task RunServerAsync(Action onShow, Action onQuit, Action<AnchorEdge, int, int> onToggleAt, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await using var server = new NamedPipeServerStream(Name, PipeDirection.In, 1,
                    PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await server.WaitForConnectionAsync(ct).ConfigureAwait(false);
                using var reader = new StreamReader(server);
                var line = await reader.ReadLineAsync(ct).ConfigureAwait(false);
                if (line == ShowCommand) onShow();
                else if (line == QuitCommand) onQuit();
                else if (PipeCommand.TryParseToggleAt(line, out var edge, out var x, out var y)) onToggleAt(edge, x, y); // lo manda ZeroBar
            }
            catch (OperationCanceledException) { break; }
            catch (IOException) { /* cliente se fue; seguir escuchando */ }
        }
    }
}
