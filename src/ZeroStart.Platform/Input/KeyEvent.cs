namespace ZeroStart.Platform.Input;

/// <summary>Evento de teclado crudo del hook (sin procesar). Struct pequeño: se copia a una cola sin locks ni allocations.</summary>
internal readonly struct KeyEvent
{
    public readonly ushort Vk;
    public readonly ushort Scan;
    public readonly uint Flags; // KBDLLHOOKSTRUCT.flags (LLKHF_*)
    public readonly uint Time;  // KBDLLHOOKSTRUCT.time (ms)
    public readonly bool IsDown;

    public KeyEvent(ushort vk, ushort scan, uint flags, uint time, bool isDown)
    {
        Vk = vk;
        Scan = scan;
        Flags = flags;
        Time = time;
        IsDown = isDown;
    }
}

/// <summary>Destino de los eventos del hook. <see cref="OnKey"/> corre en el callback LL: no bloquea, no asigna, no hace I/O.</summary>
internal interface IKeyEventSink
{
    void OnKey(in KeyEvent e);
}
