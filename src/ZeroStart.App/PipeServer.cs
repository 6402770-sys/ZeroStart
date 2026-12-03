using System.IO;
using System.IO.Pipes;

namespace ZeroStart.App;

/// <summary>Canal "mostrar" entre instancias. Servidor asíncrono sin polling: espera conexiones con await.</summary>
public static class ShowPipe
{
    public const string Name = "ZeroStart.Show";

    public static bool TrySignalRunningInstance()
    {
        try
        {
            using var client = new NamedPipeClientStream(".", Name, PipeDirection.Out);
            client.Connect(1000);
            using var writer = new StreamWriter(client) { AutoFlush = true };
            writer.WriteLine("show");
            return true;
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public static async Task RunServerAsync(Action onShow, CancellationToken ct)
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
                if (line == "show") onShow();
            }
            catch (OperationCanceledException) { break; }
            catch (IOException) { /* cliente se fue; seguir escuchando */ }
        }
    }
}
