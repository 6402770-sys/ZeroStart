namespace ZeroStart.Core.Settings;

/// <summary>Páginas de la ventana de configuración.</summary>
public enum SettingsPage { General, Apps, Files, Clipboard, Snippets, Web, Windows, Shortcuts, Appearance, About }

/// <summary>Abre la ventana de configuración (la implementa App; Core no conoce WPF).</summary>
public interface ISettingsLauncher
{
    /// <summary>Abre (o activa) la configuración en <paramref name="page"/>; con <paramref name="appId"/> selecciona esa app en Apps y categorías.</summary>
    void Open(SettingsPage page = SettingsPage.General, string? appId = null);
}
