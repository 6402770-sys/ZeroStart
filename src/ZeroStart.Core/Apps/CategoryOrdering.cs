namespace ZeroStart.Core.Apps;

/// <summary>Lógica pura de orden, ocultas y overrides de categorías (la usan el launcher y la ventana de configuración).</summary>
public static class CategoryOrdering
{
    private static readonly StringComparer Cmp = StringComparer.OrdinalIgnoreCase;

    /// <summary>
    /// Orden efectivo: primero <paramref name="saved"/> (solo las que son por defecto o están presentes), luego las
    /// categorías por defecto y al final el resto de <paramref name="present"/> alfabéticamente.
    /// </summary>
    public static List<string> Effective(IReadOnlyList<string> saved, IEnumerable<string> present)
    {
        var presentSet = new HashSet<string>(present, Cmp);
        var defaults = Categories.Default.Select(c => c.Name).ToList();
        var result = new List<string>();
        var seen = new HashSet<string>(Cmp);
        foreach (var n in saved)
        {
            if (string.IsNullOrWhiteSpace(n) || !seen.Add(n)) continue;
            if (presentSet.Contains(n) || defaults.Contains(n, Cmp)) result.Add(n);
            else seen.Remove(n);
        }
        foreach (var n in defaults) if (seen.Add(n)) result.Add(n);
        foreach (var n in presentSet.OrderBy(k => k, StringComparer.CurrentCultureIgnoreCase)) if (seen.Add(n)) result.Add(n);
        return result;
    }

    /// <summary>Mueve <paramref name="name"/> <paramref name="delta"/> posiciones dentro de <paramref name="order"/> (acotado). Devuelve el orden completo nuevo.</summary>
    public static List<string> Move(IReadOnlyList<string> order, string name, int delta)
    {
        var list = order.ToList();
        int i = list.FindIndex(n => Cmp.Equals(n, name));
        if (i < 0) return list;
        int j = Math.Clamp(i + delta, 0, list.Count - 1);
        if (j == i) return list;
        var item = list[i];
        list.RemoveAt(i);
        list.Insert(j, item);
        return list;
    }

    public static List<string> SetHidden(IReadOnlyList<string> hidden, string name, bool hide)
    {
        var list = hidden.Where(n => !Cmp.Equals(n, name)).ToList();
        if (hide) list.Add(name);
        return list;
    }

    public static bool IsHidden(IReadOnlyList<string> hidden, string name) => hidden.Contains(name, Cmp);

    /// <summary>Override de una app. Si <paramref name="category"/> es la de por defecto, se quita el override.</summary>
    public static Dictionary<string, string> SetOverride(IReadOnlyDictionary<string, string> overrides, string appId,
        string category, string defaultCategory)
    {
        var d = new Dictionary<string, string>(overrides, StringComparer.Ordinal);
        if (string.Equals(category, defaultCategory, StringComparison.OrdinalIgnoreCase)) d.Remove(appId);
        else d[appId] = category;
        return d;
    }

    public static Dictionary<string, string> ResetOverride(IReadOnlyDictionary<string, string> overrides, string appId)
    {
        var d = new Dictionary<string, string>(overrides, StringComparer.Ordinal);
        d.Remove(appId);
        return d;
    }
}
