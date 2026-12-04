using ZeroStart.Core.Localization;
using System.Diagnostics;
using ZeroStart.Core.Clipboard;
using ZeroStart.Core.Search;
using ZeroStart.Core.Shell;
using ZeroStart.Core.Shortcuts;

namespace ZeroStart.Core.Files;

/// <summary>
/// Acciones de un archivo o carpeta con el orden, los nombres y los grupos del menú contextual de Windows 11. Cada una solo
/// aparece si aplica (Ejecutar como administrador solo en ejecutables, Abrir en Terminal solo con wt.exe, etc.).
/// Sin <see cref="IShellItemActions"/> (tests) faltan las que necesitan lo nativo (copiar, cortar, eliminar, propiedades…).
/// </summary>
public sealed class FileActions
{
    /// <summary>Título de la acción que entra a una carpeta dentro de la launcher (F5d).</summary>
    public static string ExploreTitle => L.T("Explorar en ZeroStart", "Explore in ZeroStart");

    private static readonly string[] AdminExtensions = [".exe", ".msi", ".bat", ".cmd", ".ps1", ".lnk"];

    private static readonly string[] TextExtensions =
    [
        ".txt", ".log", ".md", ".ini", ".cfg", ".conf", ".json", ".xml", ".yaml", ".yml", ".csv", ".bat", ".cmd", ".ps1", ".reg", ".config",
    ];

    private readonly FilesDatabase? _db;
    private readonly IClipboardWriter _clipboard;
    private readonly Action<ProcessStartInfo> _start;
    private readonly ShortcutMap _map;
    private readonly IShellItemActions? _shell;

    /// <param name="db">files.db: se actualiza al renombrar o eliminar (null = sin índice).</param>
    public FileActions(FilesDatabase? db, IClipboardWriter clipboard, Action<ProcessStartInfo>? startProcess = null,
        ShortcutMap? map = null, IShellItemActions? shell = null)
    {
        _db = db;
        _clipboard = clipboard;
        _start = startProcess ?? (psi => Process.Start(psi)?.Dispose());
        _map = map ?? ShortcutMap.Default;
        _shell = shell;
    }

    public static bool CanRunAsAdmin(string path) => HasExtension(path, AdminExtensions);

    public static bool IsEditableText(string path) => HasExtension(path, TextExtensions);

    private static bool HasExtension(string path, string[] list)
    {
        string ext = Path.GetExtension(path);
        return ext.Length > 0 && Array.Exists(list, e => e.Equals(ext, StringComparison.OrdinalIgnoreCase));
    }

    /// <param name="exploreShortcut">false = "Explorar en ZeroStart" sin atajo (en el Inicio, donde Tab cambia de zona).</param>
    public IReadOnlyList<ResultAction> Build(string path, bool isDir, bool exploreShortcut = true)
    {
        var list = new List<ResultAction>(16);
        void Add(ResultAction a) => list.Add(a);
        Shortcut? Sc(string id) => _map.Optional(id);

        // Grupo 0: abrir.
        Add(new(L.T("Abrir", "Open"), new Shortcut(false, false, false, "Enter"), _ => Run(Open(path))));
        if (isDir)
            Add(new(ExploreTitle, exploreShortcut ? Sc(ShortcutIds.FileExplore) : null,
                ctx => { ctx.Host?.ExploreFolder(path); return Task.CompletedTask; }, After: AfterAction.Stay));
        if (!isDir && CanRunAsAdmin(path))
            Add(new(L.T("Ejecutar como administrador", "Run as administrator"), Sc(ShortcutIds.AppRunAsAdmin), _ => Run(RunAsAdmin(path))));
        if (!isDir)
            Add(new(L.T("Abrir con…", "Open with…"), Sc(ShortcutIds.FileOpenWith), _ => Run(OpenWith(path))));
        if (!isDir)
            Add(new(L.T("Abrir ubicación del archivo", "Open file location"), Sc(ShortcutIds.AppOpenLocation), _ => Run(ShowInExplorer(path)), Secondary: true));
        if (isDir && _shell?.TerminalAvailable == true)
            Add(new(L.T("Abrir en Terminal", "Open in Terminal"), Sc(ShortcutIds.FileOpenTerminal), _ => Run(OpenInTerminal(path))));
        if (!isDir && IsEditableText(path))
            Add(new(L.T("Editar en el Bloc de notas", "Edit in Notepad"), Sc(ShortcutIds.FileEditNotepad), _ => Run(EditInNotepad(path))));

        // Grupo 1: copiar.
        Add(new(L.T("Copiar como ruta de acceso", "Copy as path"), Sc(ShortcutIds.CopyExtra), _ => _clipboard.SetTextAsync(path), Group: 1));
        if (_shell is not null)
        {
            Add(new(L.T("Copiar", "Copy"), Sc(ShortcutIds.FileCopy), _ => _shell.CopyToClipboardAsync(path, cut: false), Group: 1));
            Add(new(L.T("Cortar", "Cut"), Sc(ShortcutIds.FileCut), _ => _shell.CopyToClipboardAsync(path, cut: true), Group: 1));
        }

        // Grupo 2: cambiar nombre, acceso directo, eliminar.
        Add(new(L.T("Cambiar nombre", "Rename"), Sc(ShortcutIds.FileRename), _ => Task.CompletedTask, Group: 2,
            After: AfterAction.Refresh, Edit: RenameEdit(path, isDir)));
        if (isDir && _shell is not null)
            Add(new(L.T("Anclar a Acceso rápido", "Pin to Quick access"), Sc(ShortcutIds.FilePinQuickAccess), _ => _shell.PinToQuickAccessAsync(path), Group: 2));
        if (_shell is not null)
        {
            Add(new(L.T("Crear acceso directo", "Create shortcut"), Sc(ShortcutIds.FileCreateShortcut),
                ctx => CreateShortcut(ctx, path), Group: 2, After: AfterAction.Stay));
            Add(new(L.T("Eliminar", "Delete"), Sc(ShortcutIds.FileDelete), ctx => Recycle(ctx, path), Destructive: true, Group: 2,
                After: AfterAction.Refresh));
        }

        // Grupo 3: propiedades y menú real.
        if (_shell is not null)
        {
            Add(new(L.T("Propiedades", "Properties"), Sc(ShortcutIds.FileProperties), _ => _shell.ShowPropertiesAsync(path), Group: 3));
            Add(new(L.T("Mostrar más opciones", "Show more options"), Sc(ShortcutIds.FileMoreOptions), ctx => ShowMoreOptions(ctx, path), Group: 3,
                After: AfterAction.Stay));
        }
        return list;
    }

    // --- Cambiar nombre ----------------------------------------------------------------------------------------

    private InlineEdit RenameEdit(string path, bool isDir)
    {
        string name = Path.GetFileName(path);
        if (name.Length == 0) name = path; // raíz de unidad: no se puede renombrar de verdad, el error lo dice al confirmar
        var (start, len) = FileRename.NameSelection(name, isDir);
        return new InlineEdit(name, start, len, text => Task.Run(() => Rename(path, text, isDir)));
    }

    private string? Rename(string path, string newName, bool isDir)
    {
        var (error, newPath) = FileRename.Apply(path, newName, isDir);
        if (error is not null) return error;
        if (_db is not null && newPath is not null && !string.Equals(newPath, path, StringComparison.Ordinal))
            FileIndexEdits.Rename(_db, path, newPath, isDir);
        return null;
    }

    // --- Crear acceso directo, eliminar, menú real ---------------------------------------------------------------

    private async Task CreateShortcut(ActionContext ctx, string path)
    {
        try
        {
            string name = Path.GetFileName(path);
            await _shell!.CreateDesktopShortcutAsync(path, name.Length > 0 ? name : path).ConfigureAwait(false);
            ctx.Host?.Notify(L.T("Acceso directo creado en el Escritorio.", "Shortcut created on the Desktop."));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ctx.Host?.Notify(L.T($"No se pudo crear el acceso directo ({ex.Message.TrimEnd('.', ' ')}).", $"Could not create the shortcut ({ex.Message.TrimEnd('.', ' ')})."));
        }
    }

    private async Task Recycle(ActionContext ctx, string path)
    {
        try
        {
            await _shell!.RecycleAsync(path).ConfigureAwait(false);
            if (_db is not null) FileIndexEdits.Remove(_db, path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ctx.Host?.Notify(L.T($"No se pudo enviar a la Papelera ({ex.Message.TrimEnd('.', ' ')}).", $"Could not move to the Recycle Bin ({ex.Message.TrimEnd('.', ' ')})."));
        }
    }

    private static Task ShowMoreOptions(ActionContext ctx, string path) =>
        ctx.Host is { } host ? host.ShowShellMenuAsync(path) : Task.CompletedTask;

    // --- Procesos ------------------------------------------------------------------------------------------------

    private Task Run(ProcessStartInfo psi) => Task.Run(() => _start(psi));

    internal static ProcessStartInfo Open(string path) => new(path) { UseShellExecute = true };

    internal static ProcessStartInfo RunAsAdmin(string path) => new(path) { UseShellExecute = true, Verb = "runas" };

    internal static ProcessStartInfo ShowInExplorer(string path) =>
        new("explorer.exe") { Arguments = "/select,\"" + path + "\"", UseShellExecute = false };

    internal static ProcessStartInfo OpenWith(string path) =>
        new("rundll32.exe") { Arguments = "shell32.dll,OpenAs_RunDLL \"" + path + "\"", UseShellExecute = false };

    public static ProcessStartInfo OpenInTerminal(string path) =>
        // Una barra final antes de la comilla la escaparía (C:\ → "C:\\").
        new("wt.exe") { Arguments = "-d \"" + (path.EndsWith('\\') ? path + "\\" : path) + "\"", UseShellExecute = false };

    internal static ProcessStartInfo EditInNotepad(string path) =>
        new("notepad.exe") { Arguments = "\"" + path + "\"", UseShellExecute = false };
}
