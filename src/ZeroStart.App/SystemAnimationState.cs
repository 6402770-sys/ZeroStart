using ZeroStart.Core.Commands;

namespace ZeroStart.App;

/// <summary>
/// Estado de las animaciones de Windows para la interfaz: lee <see cref="ISystemAnimations"/> (real o, en Debug con
/// ZS_FAKE_NOANIM=1, simulado) y avisa cuando cambia (WM_SETTINGCHANGE vía SystemParameters.StaticPropertyChanged; sin timers).
/// </summary>
public static class SystemAnimationState
{
    public static ISystemAnimations Source { get; } = Create();

    public static bool Enabled => Source.Enabled;

    /// <summary>Se dispara en el hilo de UI cuando cambió el interruptor de Windows (o el simulado).</summary>
    public static event Action? Changed;

    public static void Notify() => Changed?.Invoke();

    private static ISystemAnimations Create()
    {
#if DEBUG
        if (Environment.GetEnvironmentVariable("ZS_FAKE_NOANIM") == "1") return new FakeSystemAnimations();
#endif
        return new ZeroStart.Platform.Accessibility.SystemAnimations();
    }

}

#if DEBUG
/// <summary>Solo Debug: ZS_FAKE_NOANIM=1 simula animaciones apagadas; TryEnable cambia un flag en memoria (nunca toca Windows).</summary>
internal sealed class FakeSystemAnimations : ISystemAnimations
{
    private bool _enabled;
    public bool Enabled => _enabled;
    public bool TryEnable() { _enabled = true; SystemAnimationState.Notify(); return true; }
}
#endif
