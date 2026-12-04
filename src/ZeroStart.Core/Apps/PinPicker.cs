using ZeroStart.Core.Search;

namespace ZeroStart.Core.Apps;

/// <summary>Un grupo del selector "Anclar apps": una categoría y sus apps (ya filtradas y ordenadas).</summary>
public sealed record PinPickerGroup(string Category, IReadOnlyList<AppEntry> Apps);

/// <summary>Lógica pura del selector "Anclar apps": agrupado por categoría con filtro fuzzy y alternar anclado con tope.</summary>
public static class PinPicker
{
    public const int MaxPinned = 12;

    /// <summary>
    /// Agrupa <paramref name="apps"/> por categoría efectiva, en el orden de <see cref="CategoryOrdering.Effective"/> y sin las ocultas.
    /// Sin filtro: nombres alfabéticos. Con filtro: solo las que coinciden (mismo fuzzy y umbral que el provider de apps), por puntaje.
    /// Las categorías sin apps (o sin coincidencias) no aparecen.
    /// </summary>
    public static List<PinPickerGroup> Group(IReadOnlyList<AppEntry> apps, Func<AppEntry, string> categoryOf,
        IReadOnlyList<string> order, IReadOnlyList<string> hidden, string? query)
    {
        string nq = FuzzyMatcher.NormalizeQuery(query);
        bool filter = nq.Length > 0;
        var byCat = new Dictionary<string, List<(AppEntry App, float Score)>>(StringComparer.OrdinalIgnoreCase);
        foreach (var app in apps)
        {
            float s = 1f;
            if (filter)
            {
                s = FuzzyMatcher.Score(nq, app.Prepared);
                if (s < AppsProvider.MinScore) continue;
            }
            string c = categoryOf(app);
            if (!byCat.TryGetValue(c, out var list)) byCat[c] = list = [];
            list.Add((app, s));
        }

        var result = new List<PinPickerGroup>(byCat.Count);
        foreach (var name in CategoryOrdering.Effective(order, byCat.Keys))
        {
            if (CategoryOrdering.IsHidden(hidden, name) || !byCat.TryGetValue(name, out var items) || items.Count == 0) continue;
            items.Sort((a, b) =>
            {
                int byScore = filter ? b.Score.CompareTo(a.Score) : 0;
                return byScore != 0 ? byScore : string.Compare(a.App.Name, b.App.Name, StringComparison.CurrentCultureIgnoreCase);
            });
            result.Add(new PinPickerGroup(name, items.ConvertAll(i => i.App)));
        }
        return result;
    }

    /// <summary>
    /// Alterna <paramref name="id"/>: lo quita si estaba, lo agrega al final si no. Con el tope alcanzado, agregar no hace nada
    /// (<c>Blocked</c> = true); quitar siempre anda.
    /// </summary>
    public static (List<string> Pinned, bool Blocked) Toggle(IReadOnlyList<string> pinned, string id, int max = MaxPinned)
    {
        var list = pinned.ToList();
        if (list.Remove(id)) return (list, false);
        if (list.Count >= max) return (list, true);
        list.Add(id);
        return (list, false);
    }
}
