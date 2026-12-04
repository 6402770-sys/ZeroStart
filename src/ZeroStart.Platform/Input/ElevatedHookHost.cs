using System.IO.Pipes;
using System.Security.Principal;
using System.Text;
using Windows.Win32;
using Windows.Win32.Foundation;
using ZeroStart.Core.Input;

namespace ZeroStart.Platform.Input;

/// <summary>
/// Ayudante elevado (<c>ZeroStart.exe --elevated-hook</c>, lanzado por la tarea programada): instala solo el hook de la tecla
/// Windows —que con UIPI no recibe las teclas cuando una app de administrador está en primer plano— y avisa a ZeroStart por un
/// pipe. No abre ventanas, archivos, WPF ni SQLite. Se cierra solo cuando ZeroStart cierra el pipe.
/// Corre únicamente desde la copia protegida en Archivos de programa.
/// </summary>
public static class ElevatedHookHost
{
    public const int ExitOk = 0;
    public const int ExitFailed = 1;
    public const int ExitNotAllowed = 2;   // no elevado o fuera de la carpeta protegida
    public const int ExitNoServer = 3;     // ZeroStart no está escuchando
    public const int ExitProtocol = 4;     // ZeroStart no respondió "go"
    public const int ExitHookFailed = 5;
    public const int ExitWrongServer = 6;  // el pipe no es de este usuario

    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan GoTimeout = TimeSpan.FromSeconds(10);
    private static readonly UTF8Encoding Utf8 = new(false);

    /// <returns>Código de salida del proceso.</returns>
    public static int Run()
    {
        // Defensa: solo elevado y solo desde la copia que un administrador instaló (no escribible por el usuario).
        string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        if (!ElevationInfo.IsElevated() || !ElevatedHookProtocol.IsInstalledExe(Environment.ProcessPath, programFiles))
            return ExitNotAllowed;
        try { return RunAsync().GetAwaiter().GetResult(); }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine("ElevatedHookHost: " + ex);
            return ExitFailed;
        }
    }

    private static async Task<int> RunAsync()
    {
        string pipe = ElevatedHookProtocol.PipeName(System.Diagnostics.Process.GetCurrentProcess().SessionId);
        // Asíncrono: una lectura bloqueada en un handle sincrónico bloquearía también las escrituras de otro hilo.
        // Identification: el servidor (Medium) puede saber quién es el cliente pero nunca suplantar este token elevado.
        // Sin PipeOptions.CurrentUserOnly: con un token elevado .NET compara el dueño del pipe con el dueño por defecto del token
        // (Administradores), no con el usuario, y rechaza el pipe de ZeroStart. Se comprueba a mano en IsServerSameUser.
        using var client = new NamedPipeClientStream(".", pipe, PipeDirection.InOut, PipeOptions.Asynchronous, TokenImpersonationLevel.Identification);
        try
        {
            using var connectCts = new CancellationTokenSource(ConnectTimeout);
            await client.ConnectAsync(connectCts.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is OperationCanceledException or TimeoutException or IOException or UnauthorizedAccessException)
        {
            return ExitNoServer;
        }

        if (!IsServerSameUser(client)) return ExitWrongServer;
        if (!PInvoke.GetNamedPipeServerProcessId(client.SafePipeHandle, out uint serverPid))
            return ExitProtocol;

        using var reader = new StreamReader(client, Utf8, false);
        using var writer = new StreamWriter(client, Utf8) { AutoFlush = true, NewLine = "\n" };

        try
        {
            await writer.WriteLineAsync(ElevatedHookProtocol.FormatHello(ElevatedHookProtocol.Version, ElevatedHookProtocol.AppVersion)).ConfigureAwait(false);
            using var goCts = new CancellationTokenSource(GoTimeout);
            string? reply = await reader.ReadLineAsync(goCts.Token).ConfigureAwait(false);
            if (!ElevatedHookProtocol.IsGo(reply)) return ExitProtocol;
        }
        catch (Exception ex) when (ex is OperationCanceledException or IOException or ObjectDisposedException)
        {
            return ExitProtocol;
        }

        // Los toques se cuentan en el callback del hook (que no puede bloquear: un incremento y un Set) y un hilo escritor
        // los manda por el pipe. Antes de escribir se le da a ZeroStart permiso de primer plano: este proceso acaba de recibir
        // la entrada y puede cedérselo; ZeroStart no puede usar AttachThreadInput contra una ventana elevada.
        int pending = 0;
        bool stop = false;
        using var tapSignal = new AutoResetEvent(false);
        var writerFailed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var writerThread = new Thread(() =>
        {
            try
            {
                while (true)
                {
                    tapSignal.WaitOne();
                    if (Volatile.Read(ref stop)) return;
                    int n = Math.Min(Interlocked.Exchange(ref pending, 0), 4);
                    for (int i = 0; i < n; i++)
                    {
                        PInvoke.AllowSetForegroundWindow(serverPid);
                        writer.WriteLine(ElevatedHookProtocol.TapLine);
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or ObjectDisposedException)
            {
                writerFailed.TrySetResult();
            }
        })
        { Name = "ZeroStart.ElevatedHook.Writer", IsBackground = true };
        writerThread.Start();

        int exit;
        using (var hookThread = new HookThread())
        {
            hookThread.Start();
            using var hook = new KeyboardHook(hookThread, new WinTapStateMachine { Enabled = true }, () =>
            {
                Interlocked.Increment(ref pending);
                tapSignal.Set();
            });
            if (!hook.Start())
            {
                exit = ExitHookFailed;
            }
            else
            {
                // Sin timers: el hilo espera la lectura del pipe; cuando devuelve null o falla, ZeroStart cerró (o murió).
                Task readTask = ReadUntilClosedAsync(reader);
                // En reposo no hace nada: se devuelve la memoria del arranque (GC + recorte del working set), una sola vez.
                GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true);
                Memory.WorkingSet.Trim();
                await Task.WhenAny(readTask, writerFailed.Task).ConfigureAwait(false);
                exit = ExitOk;
            }
        } // aquí se desinstala el hook (hook y luego su hilo)

        Volatile.Write(ref stop, true);
        tapSignal.Set();
        writerThread.Join(1000);
        return exit;
    }

    /// <summary>El dueño del pipe es el usuario de este token (el SID de usuario es el mismo con el token elevado y con el limitado).</summary>
    private static bool IsServerSameUser(NamedPipeClientStream client)
    {
        try
        {
            using var me = WindowsIdentity.GetCurrent();
            var owner = client.GetAccessControl().GetOwner(typeof(SecurityIdentifier));
            return me.User is not null && me.User.Equals(owner);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>Descarta cualquier línea posterior a "go" y vuelve cuando el pipe se cierra o falla.</summary>
    private static async Task ReadUntilClosedAsync(StreamReader reader)
    {
        try
        {
            while (await reader.ReadLineAsync().ConfigureAwait(false) is not null) { /* el ayudante ignora todo lo que llegue */ }
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException) { /* pipe roto */ }
    }
}
