namespace ZeroStart.Core.Settings;

/// <summary>
/// Árbol de configuración del usuario. Todas las propiedades tienen default, así un settings.json viejo o
/// parcial se completa solo. Se trata como inmutable: se modifica con <c>with</c> vía SettingsStore.Update. (Usa set y no init: el source generator de System.Text.Json asigna null a los init faltantes en vez de conservar el default.)
/// </summary>
public sealed record AppSettings
{
    public GeneralSettings General { get; set; } = new();

    /// <summary>Ids de items anclados, en orden.</summary>
    public IReadOnlyList<string> Pinned { get; set; } = [];

    /// <summary>itemId → nombre de categoría elegido por el usuario.</summary>
    public IReadOnlyDictionary<string, string> CategoryOverrides { get; set; } = new Dictionary<string, string>();

    public IReadOnlyList<string> HiddenCategories { get; set; } = [];

    /// <summary>Orden de categorías; las que no figuran van al final en su orden por defecto.</summary>
    public IReadOnlyList<string> CategoryOrder { get; set; } = [];

    public FilesSettings Files { get; set; } = new();
    public WebSettings Web { get; set; } = new();
    public IReadOnlyList<Quicklink> Quicklinks { get; set; } = [];
    public IReadOnlyList<Snippet> Snippets { get; set; } = [];
    public SnippetOptions SnippetOptions { get; set; } = new();
    public ClipboardSettings Clipboard { get; set; } = new();
    public WindowsSettings Windows { get; set; } = new();
    public ShortcutSettings Shortcuts { get; set; } = new();
}

/// <summary>Overrides del usuario: id de prefijo → texto ("p ") e id de acción → "Ctrl+Shift+K". Vacío = defaults (ver ShortcutCatalog).</summary>
public sealed record ShortcutSettings
{
    public IReadOnlyDictionary<string, string> Prefixes { get; set; } = new Dictionary<string, string>();
    public IReadOnlyDictionary<string, string> Actions { get; set; } = new Dictionary<string, string>();
}

public sealed record GeneralSettings
{
    public bool WinKeyEnabled { get; set; } = true;

    /// <summary>Ayudante elevado instalado en Archivos de programa que escucha la tecla Windows también sobre apps de administrador (ver ElevatedHookProtocol). Solo tiene efecto con WinKeyEnabled.</summary>
    public bool ElevatedHook { get; set; }
    public string AlternateHotkey { get; set; } = "Alt+Space";
    public bool LaunchAtStartup { get; set; } = true;

    /// <summary>false en el primer arranque (sin settings.json): muestra el onboarding. Un archivo existente sin la propiedad cuenta como hecho (ver SettingsStore.Load).</summary>
    public bool OnboardingDone { get; set; }

    /// <summary>"System", "Light" o "Dark".</summary>
    public string Theme { get; set; } = "System";

    /// <summary>Idioma de la interfaz: "System" (el de Windows), "es" o "en" (ver <see cref="Localization.L"/>). Cambiarlo pide reiniciar.</summary>
    public string Language { get; set; } = Localization.L.System;

    /// <summary>Fondo de la launcher: "Transparent" (default de fábrica), "Acrylic" o "Mica" (render por hardware, ~30 MB más) o "Solid" (render por software y bajo consumo; ver <see cref="Appearance.Backdrop"/>). Un valor desconocido cuenta como Solid.</summary>
    public string Backdrop { get; set; } = Appearance.Backdrop.Transparent;

    /// <summary>Opacidad (%) del tinte con el fondo Transparente: 0 a 80 (se acota al usarla; ver <see cref="Appearance.Backdrop.ClampTransparentOpacity"/>). Solo de ZeroStart: no va en theme.json.</summary>
    public int TransparentOpacity { get; set; } = Appearance.Backdrop.DefaultTransparentOpacity;

    /// <summary>Animaciones de la interfaz (apertura, aparición escalonada, hover, transiciones).</summary>
    public bool Animations { get; set; } = true;
}

public sealed record FilesSettings
{
    /// <summary>Acepta variables de entorno (ej. %USERPROFILE%); usar <see cref="ResolveIndexedFolders"/>.</summary>
    public IReadOnlyList<string> IndexedFolders { get; set; } = ["%USERPROFILE%"];

    /// <summary>Nombres de carpeta/archivo que el indexador omite.</summary>
    public IReadOnlyList<string> Exclusions { get; set; } = ["AppData", "node_modules", ".git", "bin", "obj"];

    /// <summary>
    /// "Light" (default): tus carpetas indexadas completas + solo CARPETAS (hasta 4 niveles) de Archivos de programa y de
    /// las otras unidades fijas. "Full": además todas las unidades fijas completas (archivos y carpetas). Un valor
    /// desconocido, o un settings.json sin la propiedad, cuenta como "Light"; usar <see cref="ResolveIndexMode"/>.
    /// </summary>
    public string IndexMode { get; set; } = IndexModes.Light;

    /// <summary>
    /// Solo con IndexMode = "Full": también indexa Windows, ProgramData, Recovery, PerfLogs, Config.Msi y las carpetas
    /// ocultas+sistema. $Recycle.Bin y System Volume Information siguen excluidas. En Liviano se ignora. Default false.
    /// </summary>
    public bool IncludeSystemFolders { get; set; }

    /// <summary>Normaliza <see cref="IndexMode"/> a <see cref="IndexModes.Light"/> o <see cref="IndexModes.Full"/>.</summary>
    public string ResolveIndexMode() => IndexModes.Normalize(IndexMode);

    /// <summary>Expande variables de entorno en tiempo de ejecución y descarta entradas vacías.</summary>
    public IReadOnlyList<string> ResolveIndexedFolders()
    {
        var result = new List<string>(IndexedFolders.Count);
        foreach (var f in IndexedFolders)
        {
            if (string.IsNullOrWhiteSpace(f)) continue;
            result.Add(Environment.ExpandEnvironmentVariables(f.Trim()));
        }
        return result;
    }
}

public sealed record WebEngine(string Name, string UrlTemplate, string? Keyword = null);

public sealed record WebSettings
{
    /// <summary>UrlTemplate usa el marcador {query}.</summary>
    public IReadOnlyList<WebEngine> Engines { get; set; } =
    [
        new("Google", "https://www.google.com/search?q={query}"),
        new("DuckDuckGo", "https://duckduckgo.com/?q={query}"),
        new("Bing", "https://www.bing.com/search?q={query}"),
        new("YouTube", "https://www.youtube.com/results?search_query={query}", "yt"),
        new("GitHub", "https://github.com/search?q={query}", "gh"),
    ];

    public string DefaultEngine { get; set; } = "Google";
}

public sealed record Quicklink(string Name, string Keyword, string UrlTemplate);

public sealed record Snippet(string Name, string Keyword, string Text);

public sealed record SnippetOptions
{
    /// <summary>Expande la keyword mientras se tipea (hook global). Con false el hook no encola nada.</summary>
    public bool AutoExpand { get; set; } = true;

    /// <summary>Procesos (nombre de exe) en los que no se expande.</summary>
    public IReadOnlyList<string> ExcludedApps { get; set; } = ["KeePassXC.exe", "1Password.exe", "Bitwarden.exe"];
}

public sealed record ClipboardSettings
{
    public bool Enabled { get; set; } = true;
    public int MaxEntries { get; set; } = 500;
    public int MaxDays { get; set; } = 30;
    public IReadOnlyList<string> ExcludedApps { get; set; } = ["KeePassXC.exe", "1Password.exe", "Bitwarden.exe"];
}

public sealed record WindowsSettings
{
    /// <summary>commandId → hotkey (ej. "Ctrl+Alt+Left"). Vacío por defecto.</summary>
    public IReadOnlyDictionary<string, string> Hotkeys { get; set; } = new Dictionary<string, string>();
}

/// <summary>Valores de <see cref="FilesSettings.IndexMode"/>.</summary>
public static class IndexModes
{
    public const string Light = "Light";
    public const string Full = "Full";

    /// <summary>"Full" (sin distinguir mayúsculas) es Full; cualquier otra cosa, incluido null, es Light.</summary>
    public static string Normalize(string? value) =>
        string.Equals(value?.Trim(), Full, StringComparison.OrdinalIgnoreCase) ? Full : Light;
}
