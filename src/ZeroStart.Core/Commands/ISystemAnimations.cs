namespace ZeroStart.Core.Commands;

/// <summary>Interruptor "Efectos de animación" de Windows (Accesibilidad › Efectos visuales). Lo implementa Platform.</summary>
public interface ISystemAnimations
{
    /// <summary>Indica si Windows tiene las animaciones de la interfaz activadas.</summary>
    bool Enabled { get; }

    /// <summary>Activa las animaciones de Windows. Devuelve false si el sistema no aceptó el cambio.</summary>
    bool TryEnable();
}
