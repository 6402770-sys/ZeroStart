namespace ZeroStart.Core.Web;

/// <summary>Construcción y validación de URLs a partir de plantillas con el marcador {query}.</summary>
public static class WebUrl
{
    public const string Placeholder = "{query}";

    public static bool HasPlaceholder(string template) =>
        template.Contains(Placeholder, StringComparison.OrdinalIgnoreCase);

    /// <summary>Reemplaza {query} por <paramref name="query"/> escapado. Devuelve null si el resultado no es http(s).</summary>
    public static string? Build(string? template, string query)
    {
        if (string.IsNullOrWhiteSpace(template)) return null;
        string url = template.Replace(Placeholder, Uri.EscapeDataString(query), StringComparison.OrdinalIgnoreCase).Trim();
        return IsHttp(url) ? url : null;
    }

    /// <summary>
    /// URL base: la plantilla tal cual si no usa {query}; si lo usa, la raíz del sitio (esquema + host).
    /// Null si no es http(s) válida.
    /// </summary>
    public static string? BaseUrl(string? template)
    {
        string? url = Build(template, string.Empty);
        if (url is null) return null;
        if (!HasPlaceholder(template!)) return url;
        return Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.GetLeftPart(UriPartial.Authority) + "/" : null;
    }

    public static bool IsHttp(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
        && !string.IsNullOrEmpty(uri.Host);

    public static string Host(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.Host : url;
}
