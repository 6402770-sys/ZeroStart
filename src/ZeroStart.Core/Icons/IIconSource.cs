using ZeroStart.Core.Search;

namespace ZeroStart.Core.Icons;

public interface IIconSource
{
    /// <summary>Ruta de un PNG con el ícono al tamaño pedido (caché en disco), o null si no hay.</summary>
    ValueTask<string?> GetPngPathAsync(IconRef icon, int sizePx, CancellationToken ct);
}
