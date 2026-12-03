namespace ZeroStart.Core.Home;

public enum RecentKind { App, File }

/// <summary>Candidato a la lista "Recientes": <see cref="Key"/> = id de app o ruta del .lnk.</summary>
public sealed record RecentCandidate(RecentKind Kind, string Key, string Name, DateTimeOffset At);

public static class RecentsMixer
{
    /// <summary>
    /// Mezcla apps y archivos por fecha (más nuevo primero). Sin repetidos (mismo tipo y clave: gana el más nuevo).
    /// En empates de fecha van primero las apps. Devuelve a lo sumo <paramref name="max"/>.
    /// </summary>
    public static IReadOnlyList<RecentCandidate> Mix(IEnumerable<RecentCandidate> apps, IEnumerable<RecentCandidate> files, int max)
    {
        if (max <= 0) return [];
        var all = new List<RecentCandidate>();
        all.AddRange(apps);
        all.AddRange(files);
        var ordered = all
            .Select((c, i) => (c, i))
            .OrderByDescending(x => x.c.At)
            .ThenBy(x => x.c.Kind)
            .ThenBy(x => x.i)
            .Select(x => x.c);
        var seen = new HashSet<(RecentKind, string)>();
        var result = new List<RecentCandidate>(max);
        foreach (var c in ordered)
        {
            if (!seen.Add((c.Kind, c.Key))) continue;
            result.Add(c);
            if (result.Count >= max) break;
        }
        return result;
    }
}
