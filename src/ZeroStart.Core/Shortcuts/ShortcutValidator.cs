using ZeroStart.Core.Search;

namespace ZeroStart.Core.Shortcuts;

/// <summary>
/// Validación pura. <c>effective</c> es id → valor de todo el conjunto (prefijos o atajos); la entrada de
/// <c>id</c> se ignora al comparar. Devuelve null si es válido o el mensaje de error en español.
/// </summary>
public static class ShortcutValidator
{
    public const int MaxPrefixLength = 8;

    public static string? CheckPrefix(string id, string? value, IReadOnlyDictionary<string, string> effective)
    {
        if (string.IsNullOrEmpty(value)) return "El prefijo no puede estar vacío.";
        if (char.IsWhiteSpace(value[0])) return "El prefijo no puede empezar con un espacio.";
        foreach (char c in value)
            if (char.IsWhiteSpace(c) && c != ' ') return "El prefijo solo puede llevar espacios comunes.";
        if (value.Length > MaxPrefixLength) return $"El prefijo no puede tener más de {MaxPrefixLength} caracteres.";
        if (value.Contains("  ", StringComparison.Ordinal)) return "El prefijo no puede tener espacios seguidos.";
        char last = value[^1];
        if (char.IsLetterOrDigit(last))
            return "Si termina en letra o número, el prefijo debe terminar en un espacio (por ejemplo \"cb \"), para no tomar el texto normal.";
        foreach (var (otherId, other) in effective)
        {
            if (otherId == id || string.IsNullOrEmpty(other)) continue;
            string otherTitle = ShortcutCatalog.FindPrefix(otherId)?.Title ?? otherId;
            if (string.Equals(value, other, StringComparison.OrdinalIgnoreCase))
                return $"Ya lo usa \"{otherTitle}\".";
            if (other.StartsWith(value, StringComparison.OrdinalIgnoreCase) || value.StartsWith(other, StringComparison.OrdinalIgnoreCase))
                return $"Choca con el prefijo de \"{otherTitle}\" (uno empieza con el otro).";
        }
        return null;
    }

    public static string? CheckAction(string id, string? value, IReadOnlyDictionary<string, string> effective)
    {
        if (!ShortcutText.TryParse(value, out var s)) return "Atajo inválido.";
        var def = ShortcutCatalog.FindAction(id);
        if (!s.Ctrl && !s.Shift && !s.Alt && !(def?.AllowNoModifier ?? false))
            return "El atajo necesita al menos Ctrl, Shift o Alt.";
        // Ctrl+1…9 abre los anclados (fijo).
        if (s is { Ctrl: true, Shift: false, Alt: false, Key.Length: 1 } && s.Key[0] is >= '1' and <= '9')
            return "Ctrl + número está reservado para abrir las apps ancladas.";
        string canonical = ShortcutText.Format(s);
        foreach (var (otherId, other) in effective)
        {
            if (otherId == id || !ShortcutText.TryParse(other, out var o)) continue;
            if (string.Equals(ShortcutText.Format(o), canonical, StringComparison.Ordinal))
            {
                string otherTitle = ShortcutCatalog.FindAction(otherId)?.Title ?? otherId;
                return $"Ya lo usa \"{otherTitle}\".";
            }
        }
        return null;
    }
}
