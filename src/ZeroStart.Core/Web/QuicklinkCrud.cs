using ZeroStart.Core.Settings;
using ZeroStart.Core.Snippets;

namespace ZeroStart.Core.Web;

/// <summary>Validación y alta/edición/baja de quicklinks sobre <see cref="AppSettings"/> (inmutable). Mismo patrón que SnippetCrud.</summary>
public static class QuicklinkCrud
{
    /// <summary>Devuelve null si es válido. <paramref name="originalKeyword"/> = keyword del que se edita (null al agregar).</summary>
    public static string? Validate(IReadOnlyList<Quicklink> existing, Quicklink candidate, string? originalKeyword = null)
    {
        if (string.IsNullOrWhiteSpace(candidate.Name)) return "El nombre no puede estar vacío.";
        string kw = candidate.Keyword ?? "";
        if (kw.Length == 0) return "La palabra clave no puede estar vacía.";
        foreach (char c in kw)
            if (char.IsWhiteSpace(c) || char.IsControl(c)) return "La palabra clave no puede tener espacios.";
        string url = candidate.UrlTemplate?.Trim() ?? "";
        if (url.Length == 0) return "La URL no puede estar vacía.";
        if (!Uri.TryCreate(url.Replace(WebUrl.Placeholder, "x", StringComparison.Ordinal), UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            return "La URL debe empezar con http:// o https://.";
        if (!url.Contains(WebUrl.Placeholder, StringComparison.Ordinal))
            return "La URL debe incluir {query} donde va la búsqueda.";
        foreach (var q in existing)
        {
            if (originalKeyword is not null && string.Equals(q.Keyword, originalKeyword, StringComparison.OrdinalIgnoreCase)) continue;
            if (string.Equals(q.Keyword, kw, StringComparison.OrdinalIgnoreCase)) return "Ya existe un quicklink con esa palabra clave.";
        }
        return null;
    }

    public static SnippetEditResult Add(AppSettings settings, Quicklink link)
    {
        if (Validate(settings.Quicklinks, Normalize(link)) is { } error) return SnippetEditResult.Fail(error);
        return SnippetEditResult.Success(settings with { Quicklinks = [.. settings.Quicklinks, Normalize(link)] });
    }

    public static SnippetEditResult Update(AppSettings settings, string originalKeyword, Quicklink updated)
    {
        int index = IndexOf(settings.Quicklinks, originalKeyword);
        if (index < 0) return SnippetEditResult.Fail("No se encontró el quicklink.");
        var n = Normalize(updated);
        if (Validate(settings.Quicklinks, n, originalKeyword) is { } error) return SnippetEditResult.Fail(error);
        var list = settings.Quicklinks.ToList();
        list[index] = n;
        return SnippetEditResult.Success(settings with { Quicklinks = list });
    }

    public static SnippetEditResult Remove(AppSettings settings, string keyword)
    {
        int index = IndexOf(settings.Quicklinks, keyword);
        if (index < 0) return SnippetEditResult.Fail("No se encontró el quicklink.");
        var list = settings.Quicklinks.ToList();
        list.RemoveAt(index);
        return SnippetEditResult.Success(settings with { Quicklinks = list });
    }

    private static Quicklink Normalize(Quicklink l) => l with { Name = l.Name.Trim(), UrlTemplate = l.UrlTemplate.Trim() };

    private static int IndexOf(IReadOnlyList<Quicklink> list, string keyword)
    {
        for (int i = 0; i < list.Count; i++)
            if (string.Equals(list[i].Keyword, keyword, StringComparison.OrdinalIgnoreCase)) return i;
        return -1;
    }
}
