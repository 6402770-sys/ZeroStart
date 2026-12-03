namespace ZeroStart.Core.Commands;

/// <summary>Comandos de energía/sesión del menú del footer.</summary>
public interface IPowerCommands
{
    void Lock();
    void Sleep();
    void SignOut();
    void Restart();
    void Shutdown();
}
