using ZeroStart.Core.Settings;

namespace ZeroStart.Core.Appearance;

/// <summary>
/// Qué hacer para sincronizar los settings de ZeroStart (Tema, Fondo) con el tema compartido <c>theme.json</c>.
/// <see cref="SetTheme"/>/<see cref="SetBackdrop"/>: valores a poner en <c>GeneralSettings</c> (nulo = ya coincide).
/// <see cref="WriteFile"/>: contenido a escribir en el archivo (nulo = no escribir). <see cref="Accent"/>: acento a aplicar
/// ("#RRGGBB" o "System"; nulo = dejar el actual).
/// </summary>
public readonly record struct ThemeSyncPlan(string? SetTheme, string? SetBackdrop, ZeroTheme? WriteFile, string? Accent)
{
    public static ThemeSyncPlan None => default;

    /// <summary>No hay nada que escribir ni en settings ni en el archivo (el acento puede igual aplicarse).</summary>
    public bool IsNoOp => SetTheme is null && SetBackdrop is null && WriteFile is null;
}

/// <summary>
/// Decisiones puras de la sincronización con <c>theme.json</c> (sin I/O). Anti-bucle: solo se escribe donde hay diferencia,
/// y tras escribir los dos lados coinciden, así que el eco (settings → archivo → watcher, o archivo → settings → Changed)
/// vuelve a evaluar sin diferencia y termina en <see cref="ThemeSyncPlan.IsNoOp"/>.
/// </summary>
public static class ThemeSync
{
    /// <summary>Modo del tema según el setting: "Light" y "Dark" exactos; cualquier otra cosa es System (igual que ThemeService.IsDark).</summary>
    public static ZeroThemeMode ModeOf(string? setting) => setting switch
    {
        "Light" => ZeroThemeMode.Light,
        "Dark" => ZeroThemeMode.Dark,
        _ => ZeroThemeMode.System,
    };

    public static string ToSetting(ZeroThemeMode mode) => mode.ToString();

    /// <summary>El tema que representan los settings de ZeroStart, con el acento dado.</summary>
    public static ZeroTheme FromSettings(GeneralSettings general, string accent = ZeroTheme.SystemAccent) => new()
    {
        Mode = ModeOf(general.Theme),
        Backdrop = Backdrop.Parse(general.Backdrop),
        Accent = ZeroTheme.TryNormalizeHexColor(accent, out string hex) ? hex : ZeroTheme.SystemAccent,
    };

    /// <summary>
    /// Arranque, antes de decidir el modo de render. Archivo válido: manda (se corrigen los settings que difieran; acento del archivo).
    /// Ausente: se crea con los valores de ZeroStart y acento "System". Ilegible/corrupto: no se toca nada (acento de Windows).
    /// </summary>
    public static ThemeSyncPlan AtStartup(ThemeFileStatus status, ZeroTheme file, GeneralSettings general) => status switch
    {
        ThemeFileStatus.Ok => FromFile(file, general) with { Accent = file.Accent },
        ThemeFileStatus.Missing => new ThemeSyncPlan(null, null, FromSettings(general), ZeroTheme.SystemAccent),
        _ => new ThemeSyncPlan(null, null, null, ZeroTheme.SystemAccent),
    };

    /// <summary>
    /// El usuario cambió settings en ZeroStart. Se escribe el archivo (conservando su acento) solo si Tema o Fondo difieren de lo
    /// que dice. Ausente o corrupto cuenta como los defaults de <see cref="ZeroTheme"/> (lo que ZeroBar asume en ese caso).
    /// </summary>
    public static ThemeSyncPlan OnSettingsChanged(ThemeFileStatus status, ZeroTheme file, GeneralSettings general)
    {
        var current = status == ThemeFileStatus.Ok ? file : ZeroTheme.Default;
        var wanted = FromSettings(general, current.Accent);
        return wanted.Mode == current.Mode && wanted.Backdrop == current.Backdrop
            ? ThemeSyncPlan.None
            : new ThemeSyncPlan(null, null, wanted, null);
    }

    /// <summary>
    /// El archivo cambió. Válido: se corrigen los settings que difieran y se aplica su acento. Borrado o corrupto: no se toca nada.
    /// Nunca escribe el archivo.
    /// </summary>
    public static ThemeSyncPlan OnFileChanged(ThemeFileStatus status, ZeroTheme file, GeneralSettings general) =>
        status == ThemeFileStatus.Ok ? FromFile(file, general) with { Accent = file.Accent } : ThemeSyncPlan.None;

    private static ThemeSyncPlan FromFile(ZeroTheme file, GeneralSettings general) => new(
        ModeOf(general.Theme) != file.Mode ? ToSetting(file.Mode) : null,
        Backdrop.Parse(general.Backdrop) != file.Backdrop ? Backdrop.ToSetting(file.Backdrop) : null,
        null,
        null);
}
