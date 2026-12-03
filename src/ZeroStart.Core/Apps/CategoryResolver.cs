using System.Reflection;
using System.Text.Json;
using ZeroStart.Core.Search;

namespace ZeroStart.Core.Apps;

/// <summary>Datos de una app que alimentan la categorización.</summary>
/// <param name="Id">Id del item ("app:…"), clave de los overrides del usuario.</param>
/// <param name="Name">Nombre visible.</param>
/// <param name="TargetPath">Ruta del exe (Win32) o null.</param>
/// <param name="Aumid">AppUserModelID (o nombre de parsing) o null.</param>
/// <param name="StartMenuFolder">Carpeta de primer nivel dentro de "Programs" del Menú Inicio, o null si está en la raíz o se desconoce.</param>
public sealed record AppDescriptor(string Id, string Name, string? TargetPath = null, string? Aumid = null, string? StartMenuFolder = null);

/// <summary>
/// Asigna categoría a una app. Orden: 1) override del usuario; 2) reglas exactas por exe o prefijo de AUMID de
/// <c>categories.json</c> (específicas: ganan a la carpeta, p. ej. Paint vive en "Accesorios" pero es Creatividad);
/// 3) carpeta del Menú Inicio de herramientas del sistema ("Herramientas de Windows"…→ Sistema); 4) palabras clave del
/// nombre (la más larga gana; palabra completa, sin mayúsculas ni tildes); 5) carpeta "Accesorios" → Productividad;
/// 6) "Otros".
/// </summary>
public sealed class CategoryResolver
{
    private const string ResourceName = "ZeroStart.Core.Apps.categories.json";

    private static readonly (string[] Folders, string Category)[] FolderMap =
    [
        (["windows tools", "herramientas de windows", "administrative tools", "herramientas administrativas",
          "system tools", "herramientas del sistema", "windows system", "sistema de windows",
          "accessibility", "accesibilidad", "windows accessibility", "accesibilidad de windows",
          "windows ease of access", "facilidad de acceso de windows", "maintenance", "mantenimiento"], "Sistema"),
    ];

    private static readonly string[] SoftProductivityFolders = ["accessories", "accesorios", "windows accessories", "accesorios de windows"];
    private static readonly string[] SkipFolders = ["startup", "inicio"];

    private readonly Dictionary<string, string> _byExe = new(StringComparer.Ordinal);
    private readonly List<(string Prefix, string Category)> _byAumid = [];
    private readonly List<(string Keyword, string Category)> _byName = [];

    private CategoryResolver() { }

    private static CategoryResolver? _default;

    /// <summary>Resolver con la tabla embebida (se carga una vez).</summary>
    public static CategoryResolver Default => _default ??= LoadEmbedded();

    public static CategoryResolver FromJson(string json)
    {
        var r = new CategoryResolver();
        using var doc = JsonDocument.Parse(json);
        foreach (var rule in doc.RootElement.GetProperty("rules").EnumerateArray())
        {
            string category = rule.GetProperty("category").GetString()!;
            if (rule.TryGetProperty("exe", out var exes))
                foreach (var e in exes.EnumerateArray())
                    r._byExe.TryAdd(Norm(e.GetString()!), category);
            if (rule.TryGetProperty("aumid", out var aumids))
                foreach (var a in aumids.EnumerateArray())
                    r._byAumid.Add((Norm(a.GetString()!), category));
            if (rule.TryGetProperty("name", out var names))
                foreach (var n in names.EnumerateArray())
                    r._byName.Add((Norm(n.GetString()!), category));
        }
        // Más largo primero: el prefijo / keyword más específico gana.
        r._byAumid.Sort((x, y) => y.Prefix.Length.CompareTo(x.Prefix.Length));
        r._byName.Sort((x, y) => y.Keyword.Length.CompareTo(x.Keyword.Length));
        return r;
    }

    private static CategoryResolver LoadEmbedded()
    {
        using var s = typeof(CategoryResolver).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException("Falta el recurso " + ResourceName);
        using var reader = new StreamReader(s);
        return FromJson(reader.ReadToEnd());
    }

    /// <summary>true si la app vive en una carpeta que no se lista (Inicio automático).</summary>
    public static bool ShouldSkip(string? startMenuFolder) =>
        !string.IsNullOrEmpty(startMenuFolder) && Array.IndexOf(SkipFolders, Norm(startMenuFolder)) >= 0;

    /// <param name="overrides">itemId → categoría elegida por el usuario (puede ser null).</param>
    public string Resolve(AppDescriptor app, IReadOnlyDictionary<string, string>? overrides = null)
    {
        if (overrides is not null && overrides.TryGetValue(app.Id, out var user) && !string.IsNullOrWhiteSpace(user))
            return user;

        if (!string.IsNullOrEmpty(app.TargetPath))
        {
            string exe = Norm(Path.GetFileName(app.TargetPath));
            if (_byExe.TryGetValue(exe, out var c)) return c;
        }

        string? aumid = string.IsNullOrEmpty(app.Aumid) ? null : Norm(app.Aumid);
        if (aumid is not null)
            foreach (var (prefix, cat) in _byAumid)
                if (aumid.StartsWith(prefix, StringComparison.Ordinal)) return cat;

        string? folder = string.IsNullOrEmpty(app.StartMenuFolder) ? null : Norm(app.StartMenuFolder);
        if (folder is not null)
            foreach (var (folders, cat) in FolderMap)
                if (Array.IndexOf(folders, folder) >= 0) return cat;

        string name = Norm(app.Name);
        foreach (var (keyword, cat) in _byName)
            if (ContainsWord(name, keyword)) return cat;

        if (folder is not null && Array.IndexOf(SoftProductivityFolders, folder) >= 0) return "Productividad";
        return Categories.Other;
    }

    private static string Norm(string s) => FuzzyMatcher.NormalizeQuery(s);

    /// <summary>El keyword aparece en el texto delimitado por no-alfanuméricos (o los bordes).</summary>
    private static bool ContainsWord(string text, string keyword)
    {
        if (keyword.Length == 0) return false;
        int from = 0;
        while (from <= text.Length - keyword.Length)
        {
            int i = text.IndexOf(keyword, from, StringComparison.Ordinal);
            if (i < 0) return false;
            bool leftOk = i == 0 || !char.IsLetterOrDigit(text[i - 1]);
            int end = i + keyword.Length;
            bool rightOk = end == text.Length || !char.IsLetterOrDigit(text[end]);
            if (leftOk && rightOk) return true;
            from = i + 1;
        }
        return false;
    }
}
