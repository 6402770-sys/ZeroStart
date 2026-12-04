using ZeroStart.Core.Search;

namespace ZeroStart.Core.Shortcuts;

/// <summary>
/// Texto canónico de un atajo de acción: "Ctrl+Alt+Shift+Tecla" (ej. "Ctrl+OemComma"). Las teclas válidas son
/// letras, dígitos, F1–F24, Enter, Tab, Space, Backspace, Delete, Insert, Home, End, PageUp, PageDown y OemComma/Period/Minus/Plus.
/// </summary>
public static class ShortcutText
{
    private static readonly string[] Named =
    [
        "Enter", "Tab", "Space", "Backspace", "Delete", "Insert", "Home", "End", "PageUp", "PageDown",
        "OemComma", "OemPeriod", "OemMinus", "OemPlus",
    ];

    public static bool TryParse(string? text, out Shortcut shortcut)
    {
        shortcut = null!;
        if (string.IsNullOrWhiteSpace(text)) return false;
        bool ctrl = false, shift = false, alt = false;
        string? key = null;
        foreach (var raw in text.Split('+'))
        {
            string part = raw.Trim();
            if (part.Length == 0) return false;
            switch (part.ToLowerInvariant())
            {
                case "ctrl" or "control": if (ctrl) return false; ctrl = true; continue;
                case "shift": if (shift) return false; shift = true; continue;
                case "alt": if (alt) return false; alt = true; continue;
            }
            if (key is not null || !TryCanonicalKey(part, out key)) return false;
        }
        if (key is null) return false;
        shortcut = new Shortcut(ctrl, shift, alt, key);
        return true;
    }

    /// <summary>Nombre canónico de la tecla o false si no se admite.</summary>
    public static bool TryCanonicalKey(string name, out string key)
    {
        key = "";
        if (name.Length == 1)
        {
            char c = char.ToUpperInvariant(name[0]);
            if (c is (>= 'A' and <= 'Z') or (>= '0' and <= '9')) { key = c.ToString(); return true; }
            return false;
        }
        if (name.Equals("Return", StringComparison.OrdinalIgnoreCase)) name = "Enter";
        else if (name.Equals("Back", StringComparison.OrdinalIgnoreCase)) name = "Backspace";
        if ((name[0] is 'F' or 'f') && int.TryParse(name.AsSpan(1), System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out int n) && n is >= 1 and <= 24)
        {
            key = "F" + n;
            return true;
        }
        foreach (var k in Named)
            if (k.Equals(name, StringComparison.OrdinalIgnoreCase)) { key = k; return true; }
        return false;
    }

    public static string Format(Shortcut s)
    {
        var parts = new List<string>(4);
        if (s.Ctrl) parts.Add("Ctrl");
        if (s.Alt) parts.Add("Alt");
        if (s.Shift) parts.Add("Shift");
        parts.Add(s.Key);
        return string.Join('+', parts);
    }

    /// <summary>Cómo se muestra una tecla en un chip ("OemComma" → ",").</summary>
    public static string DisplayKey(string key) => key switch
    {
        "OemComma" => ",",
        "OemPeriod" => ".",
        "OemMinus" => "-",
        "OemPlus" => "+",
        _ => key,
    };
}
