namespace ZeroStart.Core.Input;

/// <summary>Opciones de entrada global: toque de la tecla Windows y atajo alternativo.</summary>
public sealed record KeyboardOptions(bool WinKeyEnabled = true, Hotkey Alternate = default)
{
    public Hotkey Alternate { get; init; } = Alternate.Vk == 0 ? Hotkey.AltSpace : Alternate;
}
