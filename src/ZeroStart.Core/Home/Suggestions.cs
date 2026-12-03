using ZeroStart.Core.Apps;

namespace ZeroStart.Core.Home;

/// <summary>"Sugeridos para anclar" (Inicio sin anclados): las apps de mayor frecencia y, si faltan, apps comunes del catálogo.</summary>
public static class Suggestions
{
    public const int Count = 5;

    /// <summary>
    /// Candidatos de nombre, uno por casilla, en el orden de las apps comunes: Explorador de archivos, navegador, Terminal,
    /// Configuración, Bloc de notas. <paramref name="browserNames"/> son los nombres del navegador predeterminado (puede ir vacío); Edge siempre
    /// queda como alternativa.
    /// </summary>
    public static IReadOnlyList<string[]> CommonSlots(IReadOnlyList<string> browserNames) =>
    [
        ["Explorador de archivos", "File Explorer", "Explorador de Windows"],
        [.. browserNames, "Microsoft Edge", "Edge"],
        ["Terminal", "Windows Terminal"],
        ["Configuración", "Settings"],
        ["Bloc de notas", "Notepad"],
    ];

    /// <summary>
    /// <paramref name="boost"/> da la frecencia de un id (0 = nunca usada). Primero las apps con frecencia (mayor primero, empate por nombre);
    /// luego las comunes que existan en el catálogo (nombre exacto sin distinguir mayúsculas); sin repetidos; hasta <paramref name="count"/>.
    /// </summary>
    public static IReadOnlyList<AppEntry> Pick(IReadOnlyList<AppEntry> catalog, Func<string, double> boost,
        IReadOnlyList<string> browserNames, int count = Count)
    {
        var result = new List<AppEntry>(count);
        var used = new HashSet<string>(StringComparer.Ordinal);

        foreach (var a in catalog
                     .Select(a => (App: a, Score: boost(a.Id)))
                     .Where(x => x.Score > 0)
                     .OrderByDescending(x => x.Score)
                     .ThenBy(x => x.App.Name, StringComparer.CurrentCultureIgnoreCase)
                     .Select(x => x.App))
        {
            if (result.Count >= count) return result;
            if (used.Add(a.Id)) result.Add(a);
        }

        foreach (var slot in CommonSlots(browserNames))
        {
            if (result.Count >= count) break;
            foreach (var name in slot)
            {
                var hit = catalog.FirstOrDefault(a => string.Equals(a.Name, name, StringComparison.CurrentCultureIgnoreCase));
                if (hit is null) continue;
                if (used.Add(hit.Id)) result.Add(hit);
                break;
            }
        }
        return result;
    }

    /// <summary>Nombres probables de la app del navegador según el ProgId predeterminado de http (ej. "ChromeHTML" → "Google Chrome").</summary>
    public static IReadOnlyList<string> BrowserNamesFor(string? progId)
    {
        if (string.IsNullOrWhiteSpace(progId)) return [];
        string p = progId.ToLowerInvariant();
        if (p.StartsWith("chromehtml")) return ["Google Chrome", "Chrome"];
        if (p.StartsWith("msedge")) return ["Microsoft Edge"];
        if (p.StartsWith("firefox")) return ["Firefox", "Mozilla Firefox"];
        if (p.StartsWith("bravehtml")) return ["Brave"];
        if (p.StartsWith("opera")) return ["Opera", "Opera GX"];
        if (p.StartsWith("vivaldi")) return ["Vivaldi"];
        if (p.StartsWith("arc")) return ["Arc"];
        return [];
    }
}
