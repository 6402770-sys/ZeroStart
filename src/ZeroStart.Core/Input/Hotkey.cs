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
}
