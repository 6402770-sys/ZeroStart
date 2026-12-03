namespace ZeroStart.Core.Apps;

/// <summary>Lanza y administra una app del catálogo (la usan la vista Inicio y las acciones de los resultados).</summary>
public interface IAppLauncher
{
    Task LaunchAsync(AppEntry app, bool runAsAdmin = false);

    /// <summary>Abre el Explorador con el exe seleccionado (solo apps con <see cref="AppEntry.HasTargetFile"/>).</summary>
    Task OpenLocationAsync(AppEntry app);

    /// <summary>Abre Configuración › Aplicaciones instaladas (no desinstala nada por sí mismo).</summary>
    Task UninstallAsync(AppEntry app);
}
