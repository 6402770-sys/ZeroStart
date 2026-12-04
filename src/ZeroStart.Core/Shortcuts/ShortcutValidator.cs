using ZeroStart.Core.Localization;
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
        if (string.IsNullOrEmpty(value)) return L.T("El prefijo no puede estar vacío.", "The prefix cannot be empty.");
        if (char.IsWhiteSpace(value[0])) return L.T("El prefijo no puede empezar con un espacio.", "The prefix cannot start with a space.");
        foreach (char c in value)
            if (char.IsWhiteSpace(c) && c != ' ') return L.T("El prefijo solo puede llevar espacios comunes.", "The prefix can only contain regular spaces.");
        if (value.Length > MaxPrefixLength) return L.T($"El prefijo no puede tener más de {MaxPrefixLength} caracteres.", $"The prefix cannot be longer than {MaxPrefixLength} characters.");
        if (value.Contains("  ", StringComparison.Ordinal)) return L.T("El prefijo no puede tener espacios seguidos.", "The prefix cannot have consecutive spaces.");
        char last = value[^1];
        if (char.IsLetterOrDigit(last))
            return L.T("Si termina en letra o número, el prefijo debe terminar en un espacio (por ejemplo \"cb \"), para no tomar el texto normal.", "If it ends in a letter or number, the prefix must end with a space (for example \"cb \"), so it does not capture normal text.");
        foreach (var (otherId, other) in effective)
        {
            if (otherId == id || string.IsNullOrEmpty(other)) continue;
            string otherTitle = ShortcutCatalog.FindPrefix(otherId)?.Title ?? otherId;
            if (string.Equals(value, other, StringComparison.OrdinalIgnoreCase))
                return L.T($"Ya lo usa \"{otherTitle}\".", $"Already used by \"{otherTitle}\".");
            if (other.StartsWith(value, StringComparison.OrdinalIgnoreCase) || value.StartsWith(other, StringComparison.OrdinalIgnoreCase))
                return L.T($"Choca con el prefijo de \"{otherTitle}\" (uno empieza con el otro).", $"Conflicts with the prefix of \"{otherTitle}\" (one starts with the other).");
        }
        return null;
    }

    public static string? CheckAction(string id, string? value, IReadOnlyDictionary<string, string> effective)
    {
        if (!ShortcutText.TryParse(value, out var s)) return L.T("Atajo inválido.", "Invalid shortcut.");
        var def = ShortcutCatalog.FindAction(id);
        if (!s.Ctrl && !s.Shift && !s.Alt && !(def?.AllowNoModifier ?? false))
            return L.T("El atajo necesita al menos Ctrl, Shift o Alt.", "The shortcut needs at least Ctrl, Shift or Alt.");
        // Ctrl+1…9 abre los anclados (fijo).
        if (s is { Ctrl: true, Shift: false, Alt: false, Key.Length: 1 } && s.Key[0] is >= '1' and <= '9')
            return L.T("Ctrl + número está reservado para abrir las apps ancladas.", "Ctrl + number is reserved for opening pinned apps.");
        string canonical = ShortcutText.Format(s);
        foreach (var (otherId, other) in effective)
        {
            if (otherId == id || !ShortcutText.TryParse(other, out var o)) continue;
            if (string.Equals(ShortcutText.Format(o), canonical, StringComparison.Ordinal))
            {
                string otherTitle = ShortcutCatalog.FindAction(otherId)?.Title ?? otherId;
                return L.T($"Ya lo usa \"{otherTitle}\".", $"Already used by \"{otherTitle}\".");
            }
        }
        return null;
    }
}
