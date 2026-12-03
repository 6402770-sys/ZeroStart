using ZeroStart.Core.Search;

namespace ZeroStart.Platform.Shell;

/// <summary>
/// Mapa nombre de acceso directo → carpeta de primer nivel dentro de Start Menu\Programs (por ejemplo
/// "Windows Tools", "Accessories"), para categorizar. Se arma con un recorrido de *.lnk de las dos carpetas.
/// </summary>
internal static class StartMenuFolders
{
    /// <summary>Carpetas "Programs" del menú Inicio: la del equipo (ProgramData) y la del usuario (AppData).</summary>
    public static string[] Roots() =>
    [
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Microsoft", "Windows", "Start Menu", "Programs"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Microsoft", "Windows", "Start Menu", "Programs"),
    ];

    public static Dictionary<string, string> Build()
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var root in Roots())
        {
            if (!Directory.Exists(root)) continue;
            try
            {
                foreach (var file in Directory.EnumerateFiles(root, "*.lnk", SearchOption.AllDirectories))
                {
                    string rel = Path.GetRelativePath(root, file);
                    int sep = rel.IndexOf(Path.DirectorySeparatorChar);
                    if (sep < 0) continue; // en la raíz: sin carpeta
                    string key = FuzzyMatcher.NormalizeQuery(Path.GetFileNameWithoutExtension(rel));
                    map.TryAdd(key, rel[..sep]);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* carpeta inaccesible */ }
        }
        return map;
    }

    public static string? Lookup(Dictionary<string, string> map, string appName) =>
        map.TryGetValue(FuzzyMatcher.NormalizeQuery(appName), out var f) ? f : null;
}
