using ZeroStart.Core.Search;

namespace ZeroStart.Core.Shortcuts;

/// <summary>Prefijo de búsqueda configurable. <see cref="Title"/> es el nombre del chip del launcher.</summary>
public sealed record PrefixDef(string Id, string Title, string Description, string Default);

/// <summary>Atajo de acción configurable (con modificadores salvo que <see cref="AllowNoModifier"/>).</summary>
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
}

/// <summary>Catálogo de lo configurable: ids, títulos en español y valores por defecto.</summary>
public static class ShortcutCatalog
{
    public static IReadOnlyList<PrefixDef> Prefixes { get; } =
    [
        new(ShortcutIds.PrefixCommands, "Comandos", "Comandos del sistema y de ventanas", SearchPrefixes.Commands),
        new(ShortcutIds.PrefixFiles, "Archivos", "Búsqueda de archivos", SearchPrefixes.Files),
        new(ShortcutIds.PrefixCalculator, "Calculadora", "Calculadora y conversión de unidades", SearchPrefixes.Calculator),
        new(ShortcutIds.PrefixClipboard, "Portapapeles", "Historial del portapapeles", SearchPrefixes.Clipboard),
        new(ShortcutIds.PrefixWindows, "Ventanas", "Ventanas abiertas", SearchPrefixes.Windows),
        new(ShortcutIds.PrefixSnippets, "Snippets", "Snippets guardados", SearchPrefixes.Snippets),
    ];

    public static IReadOnlyList<ActionDef> Actions { get; } =
    [
        new(ShortcutIds.LauncherActions, "Abrir el panel de acciones", "Ctrl+K"),
        new(ShortcutIds.LauncherSecondary, "Acción secundaria", "Ctrl+Enter"),
        new(ShortcutIds.LauncherSettings, "Abrir la configuración", "Ctrl+OemComma"),
        new(ShortcutIds.ItemPin, "Anclar o desanclar", "Ctrl+P"),
        new(ShortcutIds.AppRunAsAdmin, "Ejecutar como administrador", "Ctrl+Shift+Enter"),
        new(ShortcutIds.AppOpenLocation, "Abrir ubicación (apps y archivos)", "Ctrl+O"),
        new(ShortcutIds.AppMoveCategory, "Mover a categoría", "Ctrl+M"),
        new(ShortcutIds.CopyExtra, "Copiar ruta, URL o expresión", "Ctrl+Shift+C"),
        new(ShortcutIds.ClipboardPin, "Fijar en el portapapeles", "Ctrl+Shift+P"),
        new(ShortcutIds.ClipboardDelete, "Eliminar del portapapeles", "Ctrl+Backspace"),
        new(ShortcutIds.WindowClose, "Cerrar ventana", "Ctrl+W"),
    ];

    public static PrefixDef? FindPrefix(string id) => Prefixes.FirstOrDefault(p => p.Id == id);
    public static ActionDef? FindAction(string id) => Actions.FirstOrDefault(a => a.Id == id);
}
