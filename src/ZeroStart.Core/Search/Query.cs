using ZeroStart.Core.Localization;

namespace ZeroStart.Core.Search;

/// <summary>Prefijos de búsqueda por defecto (SPEC §Modelo de búsqueda). "cb " y "w " incluyen el espacio.</summary>
public static class SearchPrefixes
{
    public const string Commands = ">";
    public const string Files = "/";
    public const string Calculator = "=";
    public const string Clipboard = "cb ";
    public const string Windows = "w ";
    public const string Snippets = "!";
}

/// <summary>Nombres de secciones con tratamiento especial en el motor.</summary>
public static class SearchSections
{
    public static string Calculator => L.T("Calculadora", "Calculator");
    public static string BestMatch => L.T("Mejor coincidencia", "Best match");
}

/// <summary>
/// Consulta parseada. <see cref="Raw"/> es lo que tipeó el usuario, <see cref="Text"/> el texto sin prefijo
/// (recortado) y <see cref="Prefix"/> el prefijo reconocido tal como lo declara el provider (o null).
/// </summary>
public sealed record Query(string Raw, string Text, string? Prefix = null)
{
    /// <summary>
    /// Parsea <paramref name="raw"/> contra una lista de prefijos conocidos (ordenados de más largo a más corto).
    /// La comparación ignora mayúsculas. Sin coincidencia, Prefix es null y Text es el texto recortado.
    /// </summary>
    public static Query Parse(string? raw, IReadOnlyList<string> prefixesLongestFirst)
    {
        raw ??= string.Empty;
        ReadOnlySpan<char> s = raw.AsSpan().TrimStart();
        for (int i = 0; i < prefixesLongestFirst.Count; i++)
        {
            string p = prefixesLongestFirst[i];
            if (p.Length > 0 && s.StartsWith(p, StringComparison.OrdinalIgnoreCase))
                return new Query(raw, s[p.Length..].Trim().ToString(), p);
        }
        return new Query(raw, s.Trim().ToString(), null);
    }
}
