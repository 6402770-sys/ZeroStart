namespace ZeroStart.Core.Input;

/// <summary>Modificadores de un atajo global. Los valores coinciden con MOD_* de Win32.</summary>
[Flags]
public enum HotkeyModifiers
{
    None = 0,
    Alt = 0x1,
    Control = 0x2,
    Shift = 0x4,
    Win = 0x8,
}

/// <summary>Atajo global: modificadores más código de tecla virtual.</summary>
public readonly record struct Hotkey(HotkeyModifiers Modifiers, ushort Vk)
{
    public const ushort VkSpace = 0x20;

    public static Hotkey AltSpace => new(HotkeyModifiers.Alt, VkSpace);

    private static readonly (string Name, ushort Vk)[] NamedKeys =
    [
        ("Left", 0x25), ("Up", 0x26), ("Right", 0x27), ("Down", 0x28), ("Enter", 0x0D), ("Space", 0x20),
        ("Home", 0x24), ("End", 0x23), ("PageUp", 0x21), ("PageDown", 0x22),
    ];

    /// <summary>
    /// Interpreta "Ctrl+Alt+Left" (modificadores Ctrl/Alt/Shift/Win, sin distinguir mayúsculas). Exige al menos un
    /// modificador y exactamente una tecla: letras, dígitos, F1–F24, flechas, Enter, Space, Home, End, PageUp, PageDown.
    /// </summary>
    public static bool TryParse(string? text, out Hotkey hotkey)
    {
        hotkey = default;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var mods = HotkeyModifiers.None;
        ushort vk = 0;
        foreach (var raw in text.Split('+'))
        {
            string part = raw.Trim();
            if (part.Length == 0) return false;
            HotkeyModifiers m = part.ToLowerInvariant() switch
            {
                "ctrl" or "control" => HotkeyModifiers.Control,
                "alt" => HotkeyModifiers.Alt,
                "shift" => HotkeyModifiers.Shift,
                "win" or "windows" => HotkeyModifiers.Win,
                _ => HotkeyModifiers.None,
            };
            if (m != HotkeyModifiers.None)
            {
                if ((mods & m) != 0) return false;
                mods |= m;
                continue;
            }
            if (vk != 0 || !TryParseKey(part, out vk)) return false;
        }
        if (vk == 0 || mods == HotkeyModifiers.None) return false;
        hotkey = new Hotkey(mods, vk);
        return true;
    }

    private static bool TryParseKey(string name, out ushort vk)
    {
        vk = 0;
        if (name.Length == 1)
        {
            char c = char.ToUpperInvariant(name[0]);
            if (c is (>= 'A' and <= 'Z') or (>= '0' and <= '9')) { vk = c; return true; }
            return false;
        }
        if ((name[0] is 'F' or 'f') && int.TryParse(name.AsSpan(1), System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out int n) && n is >= 1 and <= 24)
        {
            vk = (ushort)(0x6F + n);
            return true;
        }
        foreach (var (key, code) in NamedKeys)
            if (string.Equals(key, name, StringComparison.OrdinalIgnoreCase)) { vk = code; return true; }
        return false;
    }

    /// <summary>Formato canónico: "Ctrl+Alt+Shift+Win+Tecla".</summary>
    public override string ToString()
    {
        var parts = new List<string>(5);
        if ((Modifiers & HotkeyModifiers.Control) != 0) parts.Add("Ctrl");
        if ((Modifiers & HotkeyModifiers.Alt) != 0) parts.Add("Alt");
        if ((Modifiers & HotkeyModifiers.Shift) != 0) parts.Add("Shift");
        if ((Modifiers & HotkeyModifiers.Win) != 0) parts.Add("Win");
        string key;
        if (Vk is (>= 0x41 and <= 0x5A) or (>= 0x30 and <= 0x39)) key = ((char)Vk).ToString();
        else if (Vk is >= 0x70 and <= 0x87) key = "F" + (Vk - 0x6F);
        else
        {
            key = "0x" + Vk.ToString("X2");
            foreach (var (name, code) in NamedKeys) if (code == Vk) { key = name; break; }
        }
        parts.Add(key);
        return string.Join('+', parts);
    }
}
