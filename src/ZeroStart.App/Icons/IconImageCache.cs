using System.Windows.Media;
using System.Windows.Media.Imaging;
using ZeroStart.Core.Icons;
using ZeroStart.Core.Search;

namespace ZeroStart.App.Icons;

/// <summary>
/// Caché LRU (máx. 300) de BitmapImage congelados decodificados al tamaño final. Solo se usa desde el hilo UI.
/// Los íconos de glifo no pasan por acá (los dibuja IconView).
/// </summary>
public sealed class IconImageCache
{
    public const int MaxEntries = 300;

    private readonly IIconSource _source;
    private readonly Dictionary<(string Key, int Px), LinkedListNode<Entry>> _map = [];
    private readonly LinkedList<Entry> _lru = new();

    private sealed record Entry((string Key, int Px) K, ImageSource? Image);

    public IconImageCache(IIconSource source) => _source = source;

    /// <summary>Instancia de la app (la fija App al arrancar).</summary>
    public static IconImageCache? Instance { get; set; }

    private static (string, int) KeyOf(IconRef icon, int px) => ($"{(int)icon.Kind}:{icon.Value}", px);

    public bool TryGet(IconRef icon, int px, out ImageSource? image)
    {
        if (_map.TryGetValue(KeyOf(icon, px), out var node))
        {
            _lru.Remove(node);
            _lru.AddFirst(node);
            image = node.Value.Image;
            return true;
        }
        image = null;
        return false;
    }

    /// <summary>Carga (o devuelve de caché) el ícono; null si no existe. px = píxeles físicos.</summary>
    public async ValueTask<ImageSource?> GetAsync(IconRef icon, int px, CancellationToken ct)
    {
        if (TryGet(icon, px, out var hit)) return hit;
        string? path = null;
        try { path = await _source.GetPngPathAsync(icon, px, ct); }
        catch (OperationCanceledException) { throw; }
        catch { /* sin ícono */ }
        ct.ThrowIfCancellationRequested();
        var img = path is null ? null : Load(path, px);
        Put(KeyOf(icon, px), img);
        return img;
    }

    private static ImageSource? Load(string path, int px)
    {
        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.UriSource = new Uri(path);
            bmp.DecodePixelWidth = px;
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch { return null; }
    }

    private void Put((string, int) key, ImageSource? img)
    {
        if (_map.TryGetValue(key, out var existing)) { _lru.Remove(existing); _map.Remove(key); }
        var node = new LinkedListNode<Entry>(new Entry(key, img));
        _lru.AddFirst(node);
        _map[key] = node;
        while (_lru.Count > MaxEntries)
        {
            var last = _lru.Last!;
            _lru.RemoveLast();
            _map.Remove(last.Value.K);
        }
    }
}
