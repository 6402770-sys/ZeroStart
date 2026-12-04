namespace ZeroStart.Core.Files;

/// <summary>
/// Raíces secundarias del indexador. Modo Liviano: <see cref="Default"/> (Archivos de programa y las unidades fijas
/// que no son la del sistema; solo carpetas, hasta <see cref="FileIndexer.LightDepth"/> niveles). Modo Completo:
/// <see cref="FixedDrives"/> (todas las unidades fijas, completas). Solo API administrada (DriveInfo, variables de
/// entorno): no hace falta Win32 ni va nada en Platform.
/// </summary>
public static class LightRoots
{
    /// <summary>Raíces livianas del equipo actual. Nunca lanza: una unidad que falla se omite.</summary>
    public static IReadOnlyList<string> Default()
    {
        var roots = new List<string>();
        AddEnv(roots, "ProgramFiles");
        AddEnv(roots, "ProgramFiles(x86)");

        string systemRoot = SafeRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows));
        foreach (var root in FixedDrives())
            if (!string.Equals(root, systemRoot, StringComparison.OrdinalIgnoreCase)) roots.Add(root);
        return roots;
    }

    /// <summary>Raíz de cada unidad fija (DriveType.Fixed) lista, incluida la del sistema. Nunca lanza.</summary>
    public static IReadOnlyList<string> FixedDrives()
    {
        var roots = new List<string>();
        DriveInfo[] drives;
        try { drives = DriveInfo.GetDrives(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return roots; }

        foreach (var d in drives)
        {
            try
            {
                if (d.DriveType == DriveType.Fixed && d.IsReady) roots.Add(d.RootDirectory.FullName);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        return roots;
    }

    private static void AddEnv(List<string> roots, string name)
    {
        string? v = Environment.GetEnvironmentVariable(name);
        if (!string.IsNullOrWhiteSpace(v)) roots.Add(v.Trim());
    }

    private static string SafeRoot(string path)
    {
        try { return Path.GetPathRoot(path) ?? ""; }
        catch (ArgumentException) { return ""; }
    }
}
