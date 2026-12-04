using ZeroStart.Core.Localization;

namespace ZeroStart.Core.Files;

/// <summary>Renombrar un archivo o carpeta: validación pura del nombre y movimiento con System.IO (mensajes en el idioma actual).</summary>
public static class FileRename
{
    public static string InvalidCharsMessage => L.T("El nombre no puede tener ninguno de estos caracteres: \\ / : * ? \" < > |", "The name cannot contain any of these characters: \\ / : * ? \" < > |");
    public static string ExistsMessage => L.T("Ya existe un archivo con ese nombre.", "A file with that name already exists.");

    private static readonly char[] Invalid = ['\\', '/', ':', '*', '?', '"', '<', '>', '|'];
    private static readonly string[] Reserved =
    [
        "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    ];

    /// <summary>Rango del nombre sin la extensión (en archivos); en carpetas, todo el nombre.</summary>
    public static (int Start, int Length) NameSelection(string name, bool isDir)
    {
        if (isDir) return (0, name.Length);
        int dot = name.LastIndexOf('.');
        return dot > 0 ? (0, dot) : (0, name.Length); // ".gitignore" o sin punto: todo
    }

    /// <summary>
    /// Error de un nombre nuevo (sin tocar el disco) o null si es válido: vacío, caracteres inválidos o de control,
    /// "." / "..", punto o espacio al final y nombres reservados de Windows (CON, NUL…).
    /// </summary>
    public static string? ValidateName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return L.T("Escribí un nombre.", "Enter a name.");
        if (name.IndexOfAny(Invalid) >= 0) return InvalidCharsMessage;
        foreach (char c in name)
            if (char.IsControl(c)) return InvalidCharsMessage;
        if (name is "." or "..") return L.T("Ese nombre no es válido.", "That name is not valid.");
        if (name[^1] is '.' or ' ') return L.T("El nombre no puede terminar en punto ni en espacio.", "The name cannot end with a period or a space.");
        if (name.Length > 255) return L.T("El nombre es demasiado largo.", "The name is too long.");
        string stem = name;
        int dot = stem.IndexOf('.');
        if (dot >= 0) stem = stem[..dot];
        if (Array.Exists(Reserved, r => r.Equals(stem.TrimEnd(), StringComparison.OrdinalIgnoreCase)))
            return L.T("Ese nombre está reservado por Windows.", "That name is reserved by Windows.");
        return null;
    }

    /// <summary>
    /// Renombra <paramref name="path"/> (misma carpeta). Devuelve (null, nuevaRuta) o (mensaje de error, null).
    /// Mismo nombre = sin cambios (devuelve la misma ruta). Cambiar solo mayúsculas/minúsculas está permitido.
    /// </summary>
    public static (string? Error, string? NewPath) Apply(string path, string newName, bool isDir)
    {
        string? err = ValidateName(newName);
        if (err is not null) return (err, null);
        string? dir = Path.GetDirectoryName(path);
        if (dir is null) return (L.T("No se pudo cambiar el nombre (no tiene carpeta).", "Could not rename (it has no folder)."), null);
        string target = Path.Combine(dir, newName);
        if (string.Equals(target, path, StringComparison.Ordinal)) return (null, path);

        bool onlyCase = string.Equals(target, path, StringComparison.OrdinalIgnoreCase);
        bool sourceExists = isDir ? Directory.Exists(path) : File.Exists(path);
        if (!sourceExists) return (L.T("No se pudo cambiar el nombre (el elemento ya no existe).", "Could not rename (the item no longer exists)."), null);
        if (!onlyCase && (File.Exists(target) || Directory.Exists(target))) return (ExistsMessage, null);
        try
        {
            if (isDir) Directory.Move(path, target);
            else File.Move(path, target);
            return (null, target);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return (L.T($"No se pudo cambiar el nombre ({Reason(ex)}).", $"Could not rename ({Reason(ex)})."), null);
        }
    }

    private static string Reason(Exception ex) => ex switch
    {
        UnauthorizedAccessException => L.T("acceso denegado", "access denied"),
        PathTooLongException => L.T("la ruta es demasiado larga", "the path is too long"),
        FileNotFoundException or DirectoryNotFoundException => L.T("el elemento ya no existe", "the item no longer exists"),
        IOException io => io.Message.TrimEnd('.', ' ', '\r', '\n'),
        _ => ex.Message.TrimEnd('.', ' ', '\r', '\n'),
    };
}
