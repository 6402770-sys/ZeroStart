namespace ZeroStart.Core.Apps;

/// <summary>Lanza una app del catálogo (la usa la vista Inicio; los resultados de búsqueda traen sus propias acciones).</summary>
public interface IAppLauncher
{
    Task LaunchAsync(AppEntry app, bool runAsAdmin = false);
}
