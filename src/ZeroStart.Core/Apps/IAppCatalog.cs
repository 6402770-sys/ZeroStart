using ZeroStart.Core.Search;

namespace ZeroStart.Core.Apps;

/// <summary>
/// Id = "app:" + AUMID o ruta. <see cref="Category"/> es la categoría por defecto (sin overrides del usuario).
/// <see cref="TargetPath"/> es el exe del acceso directo (solo apps Win32; null si no se conoce) y
/// <see cref="IsPackaged"/> indica una app MSIX/UWP (sin exe accesible: no admite "como administrador" ni "abrir ubicación").
/// </summary>
public sealed record AppEntry(string Id, string Name, string Category, IconRef Icon, PreparedText Prepared,
    string? TargetPath = null, bool IsPackaged = false)
{
    /// <summary>Win32 con exe conocido: admite ejecutar como administrador y abrir su ubicación.</summary>
    public bool HasTargetFile => !IsPackaged && !string.IsNullOrEmpty(TargetPath);
}

/// <summary>Catálogo de apps instaladas (cientos de items, en memoria).</summary>
public interface IAppCatalog
{
    IReadOnlyList<AppEntry> Apps { get; }

    /// <summary>Se dispara cuando cambia el catálogo (puede ser en cualquier hilo).</summary>
    event Action? Changed;
}
