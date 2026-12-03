using ZeroStart.Core.Settings;

namespace ZeroStart.Core.Snippets;

/// <summary>Resultado de una edición: los settings nuevos o un mensaje de error en español.</summary>
public readonly record struct SnippetEditResult(AppSettings? Settings, string? Error)
{
    public bool Ok => Error is null;
    public static SnippetEditResult Success(AppSettings s) => new(s, null);
    public static SnippetEditResult Fail(string error) => new(null, error);
}

/// <summary>Validación y alta/edición/baja de snippets sobre <see cref="AppSettings"/> (inmutable). La UI es T12.</summary>
public static class SnippetCrud
{
    public const int MinKeywordLength = 2;
    public const int MaxKeywordLength = 32;

    /// <summary>
    /// Devuelve null si es válido. <paramref name="originalKeyword"/> es la keyword del snippet que se está
    /// editando (se excluye de la comprobación de unicidad); null al agregar.
    /// </summary>
    public static string? Validate(IReadOnlyList<Snippet> existing, Snippet candidate, string? originalKeyword = null)
    {
        if (string.IsNullOrWhiteSpace(candidate.Name)) return "El nombre no puede estar vacío.";
        string kw = candidate.Keyword ?? "";
        if (kw.Length == 0) return "La palabra clave no puede estar vacía.";
        foreach (char c in kw)
            if (char.IsWhiteSpace(c) || char.IsControl(c)) return "La palabra clave no puede tener espacios.";
        if (kw.Length < MinKeywordLength) return $"La palabra clave debe tener al menos {MinKeywordLength} caracteres.";
        if (kw.Length > MaxKeywordLength) return $"La palabra clave no puede superar los {MaxKeywordLength} caracteres.";
        if (string.IsNullOrEmpty(candidate.Text)) return "El texto no puede estar vacío.";
        foreach (var s in existing)
        {
            if (originalKeyword is not null && string.Equals(s.Keyword, originalKeyword, StringComparison.Ordinal)) continue;
            if (string.Equals(s.Keyword, kw, StringComparison.Ordinal)) return "Ya existe un snippet con esa palabra clave.";
        }
        return null;
    }

    public static SnippetEditResult Add(AppSettings settings, Snippet snippet)
    {
        if (Validate(settings.Snippets, snippet) is { } error) return SnippetEditResult.Fail(error);
        return SnippetEditResult.Success(settings with { Snippets = [.. settings.Snippets, snippet] });
    }

    /// <summary>Reemplaza el snippet identificado por <paramref name="originalKeyword"/> (conserva su posición).</summary>
    public static SnippetEditResult Update(AppSettings settings, string originalKeyword, Snippet updated)
    {
        int index = IndexOf(settings.Snippets, originalKeyword);
        if (index < 0) return SnippetEditResult.Fail("No se encontró el snippet.");
        if (Validate(settings.Snippets, updated, originalKeyword) is { } error) return SnippetEditResult.Fail(error);
        var list = settings.Snippets.ToList();
        list[index] = updated;
        return SnippetEditResult.Success(settings with { Snippets = list });
    }

    public static SnippetEditResult Remove(AppSettings settings, string keyword)
    {
        int index = IndexOf(settings.Snippets, keyword);
        if (index < 0) return SnippetEditResult.Fail("No se encontró el snippet.");
        var list = settings.Snippets.ToList();
        list.RemoveAt(index);
        return SnippetEditResult.Success(settings with { Snippets = list });
    }

    private static int IndexOf(IReadOnlyList<Snippet> list, string keyword)
    {
        for (int i = 0; i < list.Count; i++)
            if (string.Equals(list[i].Keyword, keyword, StringComparison.Ordinal)) return i;
        return -1;
    }
}
