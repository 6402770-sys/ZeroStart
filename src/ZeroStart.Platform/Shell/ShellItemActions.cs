using ZeroStart.Core.Localization;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Com;
using Windows.Win32.UI.Shell;
using ZeroStart.Core.Shell;
using ZeroStart.Platform.Clipboard;

namespace ZeroStart.Platform.Shell;

/// <summary>
/// <see cref="IShellItemActions"/> con CsWin32. El portapapeles va por el pool; la Papelera y el acceso directo, por un hilo
/// STA propio (se apaga ocioso); Propiedades y "Anclar a Acceso rápido" corren en el hilo UI (el diálogo de propiedades
/// necesita un hilo que siga vivo mientras está abierto). Nada se carga hasta que el usuario pide la acción.
/// </summary>
public sealed unsafe class ShellItemActions : IShellItemActions
{
    private const uint FofAllowUndo = 0x40, FofNoConfirmation = 0x10, FofSilent = 0x4, FofNoErrorUi = 0x400;
    private const uint FofxRecycleOnDelete = 0x80000;

    private const uint DropEffectCopy = 1, DropEffectMove = 2;

    private readonly StaWorker _sta = new("ZeroStart.ShellActions");
    private readonly SynchronizationContext? _ui = SynchronizationContext.Current;
    private readonly int _uiThread = Environment.CurrentManagedThreadId;
    private readonly Lazy<bool> _terminal = new(FindTerminal);

    public bool TerminalAvailable => _terminal.Value;

    private static bool FindTerminal()
    {
        string local = Environment.GetEnvironmentVariable("LOCALAPPDATA") ?? "";
        if (local.Length > 0 && File.Exists(Path.Combine(local, "Microsoft", "WindowsApps", "wt.exe"))) return true;
        string? path = Environment.GetEnvironmentVariable("PATH");
        if (path is null) return false;
        foreach (var dir in path.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            try { if (File.Exists(Path.Combine(dir.Trim(), "wt.exe"))) return true; }
            catch (ArgumentException) { /* entrada de PATH inválida */ }
        }
        return false;
    }

    // --- Portapapeles -----------------------------------------------------------------------------------------

    public Task CopyToClipboardAsync(string path, bool cut) => Task.Run(() =>
    {
        // Sin marca interna: queda en el historial del portapapeles como cualquier copia.
        if (!ClipboardNative.OpenWithRetry(0)) throw new IOException(L.T("el portapapeles está ocupado", "the clipboard is busy"));
        try
        {
            ClipboardNative.Empty();
            ClipboardNative.WriteFiles([path]);
            ClipboardNative.WriteDropEffect(cut ? DropEffectMove : DropEffectCopy);
        }
        finally { ClipboardNative.Close(); }
    });

    // --- Acceso directo ---------------------------------------------------------------------------------------

    public Task<string> CreateDesktopShortcutAsync(string targetPath, string displayName) =>
        _sta.RunAsync(() => CreateShortcut(targetPath, displayName), CancellationToken.None);

    private static string CreateShortcut(string target, string displayName)
    {
        string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        if (!Directory.Exists(desktop)) throw new IOException(L.T("no se encontró el Escritorio", "the Desktop was not found"));
        string baseName = Sanitize(displayName) + " - Acceso directo";
        string lnk = Path.Combine(desktop, baseName + ".lnk");
        for (int n = 2; File.Exists(lnk) && n < 100; n++) lnk = Path.Combine(desktop, $"{baseName} ({n}).lnk");

        IShellLinkW* link = null;
        IPersistFile* file = null;
        try
        {
            ShellLink.CreateInstance(out link).ThrowOnFailure();
            fixed (char* t = target) link->SetPath(t);
            string? dir = Directory.Exists(target) ? target : Path.GetDirectoryName(target);
            if (!string.IsNullOrEmpty(dir)) fixed (char* d = dir) link->SetWorkingDirectory(d);
            link->QueryInterface(out file).ThrowOnFailure();
            fixed (char* l = lnk) file->Save(l, true);
            return lnk;
        }
        catch (COMException ex) { throw new IOException(ex.Message.Trim(), ex); }
        finally
        {
            if (file is not null) file->Release();
            if (link is not null) link->Release();
        }
    }

    private static string Sanitize(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var chars = name.ToCharArray();
        for (int i = 0; i < chars.Length; i++)
            if (Array.IndexOf(invalid, chars[i]) >= 0) chars[i] = '_';
        string s = new string(chars).Trim().TrimEnd('.');
        return s.Length == 0 ? "Elemento" : s;
    }

    // --- Papelera ---------------------------------------------------------------------------------------------

    public Task RecycleAsync(string path) => _sta.RunAsync(() => { Recycle(path); return 0; }, CancellationToken.None);

    private static void Recycle(string path)
    {
        // Solo unidades fijas: en otras (red, extraíbles) no hay Papelera y Windows borraría de verdad.
        string? root = Path.GetPathRoot(path);
        try
        {
            if (string.IsNullOrEmpty(root) || new DriveInfo(root).DriveType != DriveType.Fixed)
                throw new IOException(L.T("este elemento no está en una unidad con Papelera", "this item is not on a drive with a Recycle Bin"));
        }
        catch (ArgumentException) { throw new IOException(L.T("este elemento no está en una unidad con Papelera", "this item is not on a drive with a Recycle Bin")); }
        if (!File.Exists(path) && !Directory.Exists(path)) throw new IOException(L.T("el elemento ya no existe", "the item no longer exists"));

        IFileOperation* op = null;
        IShellItem* item = null;
        try
        {
            FileOperation.CreateInstance(out op).ThrowOnFailure();
            // Papelera sin diálogos de Windows. Con RECYCLEONDELETE, si no se puede reciclar el error vuelve acá y no se borra.
            op->SetOperationFlags((FILEOPERATION_FLAGS)(FofAllowUndo | FofxRecycleOnDelete | FofNoConfirmation | FofSilent | FofNoErrorUi));
            PInvoke.SHCreateItemFromParsingName(path, null, out item).ThrowOnFailure();
            op->DeleteItem(item, null);
            op->PerformOperations();
            BOOL aborted = default;
            op->GetAnyOperationsAborted(&aborted);
            if (aborted || File.Exists(path) || Directory.Exists(path)) throw new IOException(L.T("Windows no pudo enviarlo a la Papelera", "Windows could not move it to the Recycle Bin"));
        }
        catch (COMException ex) { throw new IOException(ex.Message.Trim(), ex); }
        finally
        {
            if (item is not null) item->Release();
            if (op is not null) op->Release();
        }
    }

    // --- Propiedades y Acceso rápido (hilo UI) ------------------------------------------------------------------

    public Task ShowPropertiesAsync(string path) => OnUi(() =>
    {
        // Diálogo de propiedades del shell (corre en su propio hilo, pero el hilo UI sigue vivo mientras está abierto).
        var before = OwnDialogs();
        if (!PInvoke.SHObjectProperties(default, SHOP_TYPE.SHOP_FILEPATH, path, null))
            throw new IOException(L.T("Windows no pudo abrir las propiedades", "Windows could not open the properties"));
        // La launcher ya se ocultó y Windows activó otra ventana: el diálogo nace detrás. Se espera (hasta 3 s, solo ahora) a
        // que aparezca el diálogo nuevo y se lo trae al frente.
        _ = DialogFronter.BringNewDialogToFront(before);
    });

    /// <summary>Diálogos (#32770) visibles de este proceso.</summary>
    internal static HashSet<nint> OwnDialogs()
    {
        var set = new HashSet<nint>();
        var gh = GCHandle.Alloc(set);
        try { PInvoke.EnumWindows(&EnumDialogs, (LPARAM)GCHandle.ToIntPtr(gh)); }
        finally { gh.Free(); }
        return set;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvStdcall)])]
    private static BOOL EnumDialogs(HWND h, LPARAM lParam)
    {
        uint pid = 0;
        PInvoke.GetWindowThreadProcessId(h, &pid);
        if (pid != (uint)Environment.ProcessId || !PInvoke.IsWindowVisible(h)) return true;
        Span<char> cls = stackalloc char[16];
        int n = PInvoke.GetClassName(h, cls);
        if (n > 0 && cls[..n].SequenceEqual("#32770"))
            ((HashSet<nint>)GCHandle.FromIntPtr(lParam.Value).Target!).Add((nint)h.Value);
        return true;
    }

    public Task PinToQuickAccessAsync(string path) => OnUi(() =>
    {
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true, Verb = "pintohome" })?.Dispose(); }
        catch (Win32Exception ex) { throw new IOException(ex.Message.Trim(), ex); }
    });

    private Task OnUi(Action work)
    {
        if (_ui is null || Environment.CurrentManagedThreadId == _uiThread)
        {
            try { work(); return Task.CompletedTask; }
            catch (Exception ex) { return Task.FromException(ex); }
        }
        var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _ui.Post(_ =>
        {
            try { work(); tcs.SetResult(); }
            catch (Exception ex) { tcs.SetException(ex); }
        }, null);
        return tcs.Task;
    }

    // --- .lnk -------------------------------------------------------------------------------------------------

    public string? ResolveLinkTarget(string lnkPath)
    {
        // Lee el .lnk sin "resolver" (sin buscar el destino si se movió): barato y sin diálogos. Con COM en un STA propio.
        try { return _sta.RunAsync(() => ReadLinkTarget(lnkPath), CancellationToken.None).GetAwaiter().GetResult(); }
        catch (Exception ex) when (ex is COMException or IOException) { return null; }
    }

    private static string? ReadLinkTarget(string lnkPath)
    {
        IShellLinkW* link = null;
        IPersistFile* file = null;
        try
        {
            if (ShellLink.CreateInstance(out link).Failed || link is null) return null;
            if (link->QueryInterface(out file).Failed || file is null) return null;
            fixed (char* p = lnkPath) file->Load(p, 0); // STGM_READ
            char* buf = stackalloc char[1024];
            link->GetPath(buf, 1024, null, 0);
            string s = new(buf);
            return s.Length > 0 ? s : null;
        }
        catch (COMException) { return null; }
        finally
        {
            if (file is not null) file->Release();
            if (link is not null) link->Release();
        }
    }

    public string? FindStartMenuLink(string appName)
    {
        foreach (var root in StartMenuFolders.Roots())
        {
            if (!Directory.Exists(root)) continue;
            try
            {
                foreach (var f in Directory.EnumerateFiles(root, "*.lnk", SearchOption.AllDirectories))
                    if (string.Equals(Path.GetFileNameWithoutExtension(f), appName, StringComparison.OrdinalIgnoreCase)) return f;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* carpeta inaccesible */ }
        }
        return null;
    }
}

/// <summary>Trae al frente el diálogo nuevo de este proceso (no puede vivir en la clase unsafe: usa await).</summary>
internal static class DialogFronter
{
    public static async Task BringNewDialogToFront(HashSet<nint> before)
    {
        for (int i = 0; i < 50; i++)
        {
            await Task.Delay(60).ConfigureAwait(false);
            foreach (var h in ShellItemActions.OwnDialogs())
            {
                if (before.Contains(h)) continue;
                Windowing.ForegroundWindow.BringToFront(h);
                return;
            }
        }
    }
}
