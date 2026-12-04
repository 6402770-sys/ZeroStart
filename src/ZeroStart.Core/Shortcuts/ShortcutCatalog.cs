using ZeroStart.Core.Localization;
using ZeroStart.Core.Search;

namespace ZeroStart.Core.Shortcuts;

/// <summary>Prefijo de búsqueda configurable. <see cref="Title"/> es el nombre del chip del launcher.</summary>
public sealed record PrefixDef(string Id, string Title, string Description, string Default);

/// <summary>
/// Atajo de acción configurable (con modificadores salvo que <see cref="AllowNoModifier"/>). <see cref="Default"/> vacío =
/// sin atajo por defecto (se puede asignar en la configuración).
/// </summary>
public sealed record ActionDef(string Id, string Title, string Default, bool AllowNoModifier = false);

/// <summary>Ids estables de prefijos y atajos (se guardan en settings.json).</summary>
public static class ShortcutIds
{
    public const string PrefixCommands = "prefix.commands";
    public const string PrefixFiles = "prefix.files";
    public const string PrefixCalculator = "prefix.calculator";
    public const string PrefixClipboard = "prefix.clipboard";
    public const string PrefixWindows = "prefix.windows";
    public const string PrefixSnippets = "prefix.snippets";

    public const string LauncherActions = "launcher.actions";
    public const string LauncherSecondary = "launcher.secondary";
    public const string LauncherSettings = "launcher.settings";
    public const string ItemPin = "item.pin";
    public const string AppRunAsAdmin = "app.runAsAdmin";
    public const string AppOpenLocation = "app.openLocation";
    public const string AppMoveCategory = "app.moveCategory";
    public const string CopyExtra = "copy.extra";
    public const string ClipboardPin = "clipboard.pin";
    public const string ClipboardDelete = "clipboard.delete";
    public const string WindowClose = "window.close";

    // F5c: acciones del menú de archivos, carpetas y apps (como el menú contextual de Windows 11).
    public const string FileOpenWith = "file.openWith";
    public const string FileEditNotepad = "file.editNotepad";
    public const string FileOpenTerminal = "file.openTerminal";
    public const string FileCopy = "file.copy";
    public const string FileCut = "file.cut";
    public const string FileRename = "file.rename";
    public const string FileCreateShortcut = "file.createShortcut";
    public const string FileDelete = "file.delete";
    public const string FileProperties = "file.properties";
    public const string FilePinQuickAccess = "file.pinQuickAccess";
    public const string FileMoreOptions = "file.moreOptions";

    // F5d: explorar carpetas dentro del buscador.
    public const string FileExplore = "file.explore";
}

/// <summary>Catálogo de lo configurable: ids, títulos (en el idioma actual) y valores por defecto.</summary>
public static class ShortcutCatalog
{
    // Los textos dependen del idioma: se construyen por idioma (LangCache), no al inicializar el tipo.
    private static readonly LangCache<IReadOnlyList<PrefixDef>> PrefixCache = new(BuildPrefixes);
    private static readonly LangCache<IReadOnlyList<ActionDef>> ActionCache = new(BuildActions);

    public static IReadOnlyList<PrefixDef> Prefixes => PrefixCache.Value;

    public static IReadOnlyList<ActionDef> Actions => ActionCache.Value;

    private static IReadOnlyList<PrefixDef> BuildPrefixes() =>
    [
        new(ShortcutIds.PrefixCommands, L.T("Comandos", "Commands"), L.T("Comandos del sistema y de ventanas", "System and window commands"), SearchPrefixes.Commands),
        new(ShortcutIds.PrefixFiles, L.T("Archivos", "Files"), L.T("Búsqueda de archivos", "File search"), SearchPrefixes.Files),
        new(ShortcutIds.PrefixCalculator, L.T("Calculadora", "Calculator"), L.T("Calculadora y conversión de unidades", "Calculator and unit conversion"), SearchPrefixes.Calculator),
        new(ShortcutIds.PrefixClipboard, L.T("Portapapeles", "Clipboard"), L.T("Historial del portapapeles", "Clipboard history"), SearchPrefixes.Clipboard),
        new(ShortcutIds.PrefixWindows, L.T("Ventanas", "Windows"), L.T("Ventanas abiertas", "Open windows"), SearchPrefixes.Windows),
        new(ShortcutIds.PrefixSnippets, "Snippets", L.T("Snippets guardados", "Saved snippets"), SearchPrefixes.Snippets),
    ];

    private static IReadOnlyList<ActionDef> BuildActions() =>
    [
        new(ShortcutIds.LauncherActions, L.T("Abrir el panel de acciones", "Open the actions panel"), "Ctrl+K"),
        new(ShortcutIds.LauncherSecondary, L.T("Acción secundaria", "Secondary action"), "Ctrl+Enter"),
        new(ShortcutIds.LauncherSettings, L.T("Abrir la configuración", "Open settings"), "Ctrl+OemComma"),
        new(ShortcutIds.ItemPin, L.T("Anclar o desanclar", "Pin or unpin"), "Ctrl+P"),
        new(ShortcutIds.AppRunAsAdmin, L.T("Ejecutar como administrador", "Run as administrator"), "Ctrl+Shift+Enter"),
        new(ShortcutIds.AppOpenLocation, L.T("Abrir ubicación (apps y archivos)", "Open location (apps and files)"), "Ctrl+O"),
        new(ShortcutIds.AppMoveCategory, L.T("Mover a categoría", "Move to category"), "Ctrl+M"),
        new(ShortcutIds.CopyExtra, L.T("Copiar ruta, URL o expresión", "Copy path, URL or expression"), "Ctrl+Shift+C"),
        new(ShortcutIds.ClipboardPin, L.T("Fijar en el portapapeles", "Pin in clipboard"), "Ctrl+Shift+P"),
        new(ShortcutIds.ClipboardDelete, L.T("Eliminar del portapapeles", "Delete from clipboard"), "Ctrl+Backspace"),
        new(ShortcutIds.WindowClose, L.T("Cerrar ventana", "Close window"), "Ctrl+W"),
        new(ShortcutIds.FileOpenWith, L.T("Abrir con…", "Open with…"), ""),
        new(ShortcutIds.FileEditNotepad, L.T("Editar en el Bloc de notas", "Edit in Notepad"), ""),
        new(ShortcutIds.FileOpenTerminal, L.T("Abrir en Terminal", "Open in Terminal"), ""),
        new(ShortcutIds.FileCopy, L.T("Copiar archivo o carpeta", "Copy file or folder"), ""),
        new(ShortcutIds.FileCut, L.T("Cortar archivo o carpeta", "Cut file or folder"), ""),
        new(ShortcutIds.FileRename, L.T("Cambiar nombre", "Rename"), "F2", AllowNoModifier: true),
        new(ShortcutIds.FileCreateShortcut, L.T("Crear acceso directo", "Create shortcut"), ""),
        new(ShortcutIds.FileDelete, L.T("Eliminar (a la Papelera)", "Delete (to the Recycle Bin)"), "Ctrl+Shift+Delete"),
        new(ShortcutIds.FileProperties, L.T("Propiedades", "Properties"), "Alt+Enter"),
        new(ShortcutIds.FilePinQuickAccess, L.T("Anclar a Acceso rápido", "Pin to Quick access"), ""),
        new(ShortcutIds.FileMoreOptions, L.T("Mostrar más opciones", "Show more options"), "Shift+F10", AllowNoModifier: true),
        new(ShortcutIds.FileExplore, L.T("Explorar carpeta en ZeroStart", "Explore folder in ZeroStart"), "Tab", AllowNoModifier: true),
    ];

    public static PrefixDef? FindPrefix(string id) => Prefixes.FirstOrDefault(p => p.Id == id);
    public static ActionDef? FindAction(string id) => Actions.FirstOrDefault(a => a.Id == id);
}
