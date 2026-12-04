using System.IO.Pipes;
using System.Text;
using ZeroStart.Core.Input;

namespace ZeroStart.Platform.Input;

/// <summary>
/// Lado ZeroStart del ayudante elevado: servidor del pipe <c>ZeroStart.ElevatedHook.&lt;sesión&gt;</c> (una instancia, asíncrono,
/// sin polling: espera con await). Con un "hello" válido del protocolo 1 avisa (<c>onStateChanged(true, …)</c>, ANTES de contestar
/// "go", para que quien llama apague su propio hook de Win y no se dispare dos veces) y responde "go"; cada "tap" invoca
/// <c>onTap</c>. Cuando el pipe se rompe avisa <c>onStateChanged(false, false)</c> y vuelve a esperar un ayudante nuevo.
/// Los callbacks corren en hilos del pool: tienen que ser baratos y seguros entre hilos.
/// </summary>
public sealed class ElevatedHookConnection : IDisposable
{
    private const int MaxFailures = 3;
    private static readonly TimeSpan HelloTimeout = TimeSpan.FromSeconds(5);
    private static readonly UTF8Encoding Utf8 = new(false);

    private readonly Action _onTap;
    private readonly Action<bool, bool> _onStateChanged; // (conectado, versión distinta)
    private readonly CancellationTokenSource _cts = new();
    private NamedPipeServerStream? _current;
    private volatile bool _connected;
    private volatile bool _versionMismatch;
    private int _failures;
    private int _started;
    private int _disposed;

    public ElevatedHookConnection(Action onTap, Action<bool, bool> onStateChanged)
    {
        _onTap = onTap;
        _onStateChanged = onStateChanged;
    }

    public bool Connected => _connected;

    /// <summary>El ayudante conectado informó otra versión de la app (se sigue usando igual).</summary>
    public bool HelperVersionMismatch => _versionMismatch;

    /// <summary>Empieza a esperar al ayudante. Se puede llamar una sola vez.</summary>
    public void Start()
    {
        if (Interlocked.Exchange(ref _started, 1) != 0) return;
        _ = Task.Run(() => RunAsync(_cts.Token));
    }

    private async Task RunAsync(CancellationToken ct)
    {
        string name = ElevatedHookProtocol.PipeName(System.Diagnostics.Process.GetCurrentProcess().SessionId);
        while (!ct.IsCancellationRequested)
        {
            NamedPipeServerStream? server = null;
            try
            {
                server = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                Volatile.Write(ref _current, server);
                if (ct.IsCancellationRequested) break;
                await server.WaitForConnectionAsync(ct).ConfigureAwait(false);
                await ServeAsync(server, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) { break; }
            catch (ObjectDisposedException) { break; }
            catch (IOException)
            {
                // Otra instancia del pipe en uso o un ayudante que se fue en pleno handshake: se vuelve a esperar, sin bucle caliente.
                // Tope de fallos seguidos: si algo anda mal de forma persistente no se queda reintentando para siempre.
                if (++_failures >= MaxFailures || !await DelayAsync(ct).ConfigureAwait(false)) break;
            }
            finally
            {
                SetState(false, false);
                Volatile.Write(ref _current, null);
                server?.Dispose();
            }
        }
    }

    private static async Task<bool> DelayAsync(CancellationToken ct)
    {
        try { await Task.Delay(TimeSpan.FromSeconds(1), ct).ConfigureAwait(false); return true; }
        catch (OperationCanceledException) { return false; }
    }

    private async Task ServeAsync(NamedPipeServerStream server, CancellationToken ct)
    {
        using var reader = new StreamReader(server, Utf8, false);
        using var writer = new StreamWriter(server, Utf8) { AutoFlush = true, NewLine = "\n" };

        // Un cliente que conecta y no dice nada no puede ocupar el pipe para siempre.
        string? hello;
        using (var helloCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
        {
            helloCts.CancelAfter(HelloTimeout);
            try { hello = await reader.ReadLineAsync(helloCts.Token).ConfigureAwait(false); }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return; }
        }
        if (!ElevatedHookProtocol.TryParseHello(hello, out int protocol, out string version) || protocol != ElevatedHookProtocol.Version)
            return;

        _failures = 0;
        SetState(true, !string.Equals(version, ElevatedHookProtocol.AppVersion, StringComparison.Ordinal));
        await writer.WriteLineAsync(ElevatedHookProtocol.GoLine.AsMemory(), ct).ConfigureAwait(false);

        while (true)
        {
            string? line = await reader.ReadLineAsync(ct).ConfigureAwait(false);
            if (line is null) return; // el ayudante cerró
            if (ElevatedHookProtocol.IsTap(line)) _onTap();
        }
    }

    private void SetState(bool connected, bool mismatch)
    {
        if (_connected == connected && _versionMismatch == mismatch) return;
        _connected = connected;
        _versionMismatch = mismatch;
        if (Volatile.Read(ref _disposed) != 0) return; // al cerrar no se avisa: quien llama ya lo sabe
        try { _onStateChanged(connected, mismatch); }
        catch { /* un callback defectuoso no debe tumbar el servidor */ }
    }

    /// <summary>Cierra el pipe (el ayudante lo detecta y sale) y cancela la espera.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        _cts.Cancel();
        try { Volatile.Read(ref _current)?.Dispose(); } catch { /* ya cerrado */ }
        _connected = false;
        _versionMismatch = false;
    }
}
