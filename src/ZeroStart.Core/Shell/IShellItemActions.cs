namespace ZeroStart.Core.Shell;

/// <summary>
/// Acciones nativas sobre archivos, carpetas y accesos directos que usan las acciones del panel. La implementa Platform.
/// Las que fallan lanzan <see cref="IOException"/> con un mensaje legible; quien llama lo muestra.
/// </summary>
public interface IShellItemActions
{
    /// <summary>Hay Windows Terminal (wt.exe). Se consulta una vez.</summary>
    bool TerminalAvailable { get; }

    /// <summary>Pone el elemento en el portapapeles como lista de archivos (CF_HDROP); <paramref name="cut"/> = mover al pegar.</summary>
    Task CopyToClipboardAsync(string path, bool cut);

    /// <summary>Crea "&lt;displayName&gt; - Acceso directo.lnk" en el Escritorio del usuario y devuelve su ruta.</summary>
    Task<string> CreateDesktopShortcutAsync(string targetPath, string displayName);

    /// <summary>Envía el elemento a la Papelera de reciclaje (nunca borra de forma permanente).</summary>
    Task RecycleAsync(string path);

    /// <summary>Diálogo de propiedades de Windows.</summary>
    Task ShowPropertiesAsync(string path);

    /// <summary>Verbo de shell "pintohome" sobre una carpeta.</summary>
    Task PinToQuickAccessAsync(string path);

    /// <summary>Destino de un .lnk (null si no se puede resolver).</summary>
    string? ResolveLinkTarget(string lnkPath);

    /// <summary>Ruta del .lnk del Menú Inicio cuyo nombre es <paramref name="appName"/> (null si no hay).</summary>
    string? FindStartMenuLink(string appName);
}
