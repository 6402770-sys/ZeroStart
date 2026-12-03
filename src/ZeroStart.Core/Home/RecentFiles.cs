namespace ZeroStart.Core.Home;

/// <summary>Un archivo reciente de Windows: el .lnk de <c>%APPDATA%\Microsoft\Windows\Recent</c>. <see cref="Name"/> es el nombre sin ".lnk".</summary>
public sealed record RecentFile(string LnkPath, string Name, DateTimeOffset At);

/// <summary>
/// Lee los accesos recientes de Windows. Se usa SIEMPRE fuera del hilo UI (pool). Guarda una instantánea y solo vuelve a
/// leer la carpeta si cambió su LastWriteTime. Excluye los .lnk de carpetas leyendo 28 bytes del encabezado del .lnk
/// (barato); un .lnk con el destino borrado no se detecta (habría que resolver el destino).
/// </summary>
public sealed class RecentFilesReader
{
    public const int DefaultMax = 10;
    private const int Candidates = 24;
    private const int FileAttributeDirectory = 0x10;

    private readonly string _folder;
    private readonly int _max;
    private readonly object _gate = new();
    private DateTime _stamp = DateTime.MinValue;
    private volatile IReadOnlyList<RecentFile>? _snapshot;

    public RecentFilesReader(string? folder = null, int max = DefaultMax)
    {
        _folder = folder ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Microsoft", "Windows", "Recent");
        _max = max;
    }

    /// <summary>Última instantánea leída (null hasta la primera lectura). Seguro de leer desde cualquier hilo.</summary>
    public IReadOnlyList<RecentFile>? Snapshot => _snapshot;

    /// <summary>
    /// Revisa la carpeta (un stat) y la relee solo si cambió. Devuelve true si la instantánea cambió.
    /// Pensado para Task.Run al mostrar el launcher.
    /// </summary>
    public bool Refresh()
    {
        lock (_gate)
        {
            try
            {
                if (!Directory.Exists(_folder))
                {
                    bool changed = _snapshot is not { Count: 0 };
                    _snapshot = [];
                    return changed;
                }
                var stamp = Directory.GetLastWriteTimeUtc(_folder);
                if (_snapshot is not null && stamp == _stamp) return false;
                var list = Read();
                _stamp = stamp;
                _snapshot = list;
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return false;
            }
        }
    }

    private List<RecentFile> Read()
    {
        var files = new List<(string Path, DateTime At)>();
        foreach (var fi in new DirectoryInfo(_folder).EnumerateFiles("*.lnk"))
            files.Add((fi.FullName, fi.LastWriteTimeUtc));
        files.Sort(static (a, b) => b.At.CompareTo(a.At));

        var result = new List<RecentFile>(_max);
        int looked = 0;
        foreach (var (path, at) in files)
        {
            if (result.Count >= _max || looked++ >= Candidates) break;
            if (!IsUsableLnk(path)) continue;
            string name = Path.GetFileNameWithoutExtension(path);
            if (name.Length == 0) continue;
            result.Add(new RecentFile(path, name, new DateTimeOffset(at, TimeSpan.Zero)));
        }
        return result;
    }

    /// <summary>Encabezado .lnk válido (tamaño 0x4C) y destino que no es una carpeta (atributos en el offset 24).</summary>
    internal static bool IsUsableLnk(string path)
    {
        try
        {
            Span<byte> h = stackalloc byte[28];
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.None);
            if (fs.Read(h) < 28) return false;
            if (BitConverter.ToUInt32(h[..4]) != 0x4C) return false;
            uint attrs = BitConverter.ToUInt32(h.Slice(24, 4));
            return (attrs & FileAttributeDirectory) == 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
