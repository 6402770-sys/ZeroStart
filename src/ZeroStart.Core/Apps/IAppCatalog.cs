using ZeroStart.Core.Search;

namespace ZeroStart.Core.Apps;

/// <summary>Id = "app:" + AUMID o ruta. <see cref="Category"/> es la categoría por defecto (sin overrides del usuario).</summary>
public sealed record AppEntry(string Id, string Name, string Category, IconRef Icon, PreparedText Prepared);

/// <summary>Catálogo de apps instaladas (cientos de items, en memoria).</summary>
public interface IAppCatalog
{
    IReadOnlyList<AppEntry> Apps { get; }

    /// <summary>Se dispara cuando cambia el catálogo (puede ser en cualquier hilo).</summary>
    event Action? Changed;
}
