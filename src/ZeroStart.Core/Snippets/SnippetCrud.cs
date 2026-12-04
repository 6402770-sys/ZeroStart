using ZeroStart.Core.Localization;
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
        if (string.IsNullOrWhiteSpace(candidate.Name)) return L.T("El nombre no puede estar vacío.", "The name cannot be empty.");
        string kw = candidate.Keyword ?? "";
        if (kw.Length == 0) return L.T("La palabra clave no puede estar vacía.", "The keyword cannot be empty.");
        foreach (char c in kw)
            if (char.IsWhiteSpace(c) || char.IsControl(c)) return L.T("La palabra clave no puede tener espacios.", "The keyword cannot contain spaces.");
        if (kw.Length < MinKeywordLength) return L.T($"La palabra clave debe tener al menos {MinKeywordLength} caracteres.", $"The keyword must be at least {MinKeywordLength} characters long.");
        if (kw.Length > MaxKeywordLength) return L.T($"La palabra clave no puede superar los {MaxKeywordLength} caracteres.", $"The keyword cannot be longer than {MaxKeywordLength} characters.");
        if (string.IsNullOrEmpty(candidate.Text)) return L.T("El texto no puede estar vacío.", "The text cannot be empty.");
        foreach (var s in existing)
        {
            if (originalKeyword is not null && string.Equals(s.Keyword, originalKeyword, StringComparison.Ordinal)) continue;
            if (string.Equals(s.Keyword, kw, StringComparison.Ordinal)) return L.T("Ya existe un snippet con esa palabra clave.", "A snippet with that keyword already exists.");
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
        if (index < 0) return SnippetEditResult.Fail(L.T("No se encontró el snippet.", "Snippet not found."));
        if (Validate(settings.Snippets, updated, originalKeyword) is { } error) return SnippetEditResult.Fail(error);
        var list = settings.Snippets.ToList();
        list[index] = updated;
        return SnippetEditResult.Success(settings with { Snippets = list });
    }

    public static SnippetEditResult Remove(AppSettings settings, string keyword)
    {
        int index = IndexOf(settings.Snippets, keyword);
        if (index < 0) return SnippetEditResult.Fail(L.T("No se encontró el snippet.", "Snippet not found."));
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
