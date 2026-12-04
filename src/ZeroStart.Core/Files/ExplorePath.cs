namespace ZeroStart.Core.Files;

/// <summary>Carpeta a explorar (ruta completa normalizada, sin barra final salvo la raíz de una unidad) y filtro de nombres.</summary>
public readonly record struct ExploreTarget(string Folder, string Filter);

/// <summary>
/// Parseo puro del texto de búsqueda como ruta de carpeta (modo exploración, como Ejecutar de Windows). Formatos: <c>C:\…</c>
/// (cualquier unidad), <c>~\…</c> (carpeta del usuario) y <c>%VARIABLE%\…</c>. UNC no. La carpeta es todo lo que está antes de la
/// última barra invertida; lo que viene después es el filtro. Sin barra no hay exploración.
/// </summary>
public static class ExplorePath
{
    public static bool TryParse(string? text, out ExploreTarget target, string? profile = null, Func<string, string?>? env = null)
    {
        target = default;
        if (string.IsNullOrEmpty(text)) return false;
        string t = text.TrimStart();
        int last = t.LastIndexOf('\\');
        if (last < 0) return false;
        string dirPart = t[..(last + 1)];
        string filter = t[(last + 1)..].Trim();

        string? expanded = Expand(dirPart, profile, env);
        if (expanded is null || !IsDrivePath(expanded) || HasInvalidChars(expanded)) return false;
        string full;
        try { full = Path.GetFullPath(expanded); }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException) { return false; }
        if (!IsDrivePath(full)) return false;
        target = new ExploreTarget(IsRoot(full) ? full : full.TrimEnd('\\'), filter);
        return true;
    }

    /// <summary>¿Es la raíz de una unidad ("C:\")?</summary>
    public static bool IsRoot(string folder) => folder.Length == 3 && folder[1] == ':' && folder[2] == '\\';

    /// <summary>Texto de búsqueda para entrar a <paramref name="folder"/>: la ruta con barra final.</summary>
    public static string TextFor(string folder) => folder.EndsWith('\\') ? folder : folder + "\\";

    /// <summary>
    /// Retroceso: si el texto es una carpeta (termina en barra, sin filtro) que no es la raíz de una unidad, el texto de su
    /// carpeta padre (padre + barra). Null en cualquier otro caso: ahí Retroceso borra texto normalmente.
    /// </summary>
    public static string? ParentText(string? text, string? profile = null, Func<string, string?>? env = null)
    {
        if (string.IsNullOrEmpty(text) || !text.EndsWith('\\')) return null;
        if (!TryParse(text, out var target, profile, env) || target.Filter.Length > 0 || IsRoot(target.Folder)) return null;
        string? parent = Path.GetDirectoryName(target.Folder);
        return string.IsNullOrEmpty(parent) ? null : TextFor(parent);
    }

    /// <summary>Nombre para el encabezado: el de la carpeta, o la raíz ("C:\") si es una unidad.</summary>
    public static string DisplayName(string folder) =>
        IsRoot(folder) ? folder : Path.GetFileName(folder);

    private static string? Expand(string dirPart, string? profile, Func<string, string?>? env)
    {
        if (dirPart.StartsWith("~\\", StringComparison.Ordinal))
        {
            profile ??= Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return profile.Length == 0 ? null : profile.TrimEnd('\\') + dirPart[1..];
        }
        if (dirPart.Length > 0 && dirPart[0] == '%')
        {
            int close = dirPart.IndexOf('%', 1);
            if (close < 2 || close + 1 >= dirPart.Length || dirPart[close + 1] != '\\') return null;
            string? value = (env ?? Environment.GetEnvironmentVariable).Invoke(dirPart[1..close]);
            return string.IsNullOrEmpty(value) ? null : value.TrimEnd('\\') + dirPart[(close + 1)..];
        }
        return dirPart;
    }

    /// <summary>"X:\…" con letra de unidad (excluye UNC, rutas relativas y "C:algo").</summary>
    private static bool IsDrivePath(string p) =>
        p.Length >= 3 && p[0] is (>= 'A' and <= 'Z') or (>= 'a' and <= 'z') && p[1] == ':' && p[2] == '\\';

    private static bool HasInvalidChars(string p)
    {
        for (int i = 0; i < p.Length; i++)
        {
            char c = p[i];
            if (c < ' ' || c is '<' or '>' or '|' or '"' or '*' or '?') return true;
            if (c == ':' && i != 1) return true; // flujos alternativos y similares
        }
        return false;
    }
}
