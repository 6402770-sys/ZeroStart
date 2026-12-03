namespace ZeroStart.Core.Commands;

/// <summary>Comandos de energía/sesión del menú del footer y del provider de comandos.</summary>
public interface IPowerCommands
{
    /// <summary>True si el equipo soporta hibernación y está habilitada.</summary>
    bool CanHibernate { get; }

    void Lock();
    void Sleep();
    void Hibernate();
    void SignOut();
    void Restart();
    void Shutdown();

    /// <summary>Vacía la papelera sin diálogos de Windows (la confirmación la pide el launcher).</summary>
    void EmptyRecycleBin();
}
