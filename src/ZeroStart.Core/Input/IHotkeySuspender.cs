namespace ZeroStart.Core.Input;

/// <summary>Suspende/reanuda los atajos globales (el grabador de atajos los necesita libres mientras captura).</summary>
public interface IHotkeySuspender
{
    void Suspend();
    void Resume();
}
