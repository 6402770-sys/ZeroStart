using ZeroStart.Core.Shortcuts;
using System.Diagnostics;
using System.Globalization;
using ZeroStart.Core.Search;

namespace ZeroStart.Core.Commands;

/// <summary>Comandos del sistema (energía, sesión) y atajos a Configuración de Windows. Prefijo "&gt;".</summary>
public sealed class SystemCommandsProvider : ISearchProvider
{
    public const string SectionName = "Comandos";
    public const int GlobalResults = 5;
    public const int PrefixedResults = 50;
    public const string RunDialogTarget = "shell:::{2559a1f3-21d7-11d4-bdaf-00c04f60b9f0}";

    private const float GlobalMinScore = 0.45f;
    private readonly ShortcutMap _map;

    private sealed record Command(string Id, string Title, string Subtitle, string Glyph, string[] Aliases,
        string PrimaryActionTitle, Func<Task> Run, bool Destructive = false, bool NeedsHibernate = false)
    {
        public PreparedText[] Prepared { get; } = [PreparedText.Create(Title), .. Aliases.Select(PreparedText.Create)];
    }

    private readonly IPowerCommands _power;
    private readonly Action<ProcessStartInfo> _start;
    private readonly Func<bool> _terminalAvailable;
    private readonly Command[] _commands;

    /// <param name="power">Comandos de energía.</param>
    /// <param name="startProcess">Lanza procesos/URIs. Null = Process.Start con UseShellExecute.</param>
    /// <param name="windowsTerminalAvailable">Indica si existe wt.exe. Null = busca en WindowsApps.</param>
    public SystemCommandsProvider(IPowerCommands power, Action<ProcessStartInfo>? startProcess = null,
        Func<bool>? windowsTerminalAvailable = null, ShortcutMap? map = null)
    {
        _power = power;
        _map = map ?? ShortcutMap.Default;
        _start = startProcess ?? (psi => Process.Start(psi)?.Dispose());
        _terminalAvailable = windowsTerminalAvailable ?? DefaultTerminalAvailable;
        _commands = Build();
    }

    public string Id => "system";
    public IReadOnlyList<string> Prefixes => _map.Prefixes(ShortcutIds.PrefixCommands);
    public bool ParticipatesInGlobalSearch => true;
    public double Weight => 0.95;
    public int MaxResults => GlobalResults;
    public int MaxResultsFor(Query q) => q.Prefix is null ? GlobalResults : PrefixedResults;
    public bool IsFallback => false;

    private static bool DefaultTerminalAvailable()
    {
        string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WindowsApps");
        return File.Exists(Path.Combine(dir, "wt.exe"));
    }

    private Task Open(string target)
    {
        _start(new ProcessStartInfo(target) { UseShellExecute = true });
        return Task.CompletedTask;
    }

    private Command Settings(string id, string title, string page, string glyph, params string[] aliases) =>
        new(id, title, "Configuración de Windows", glyph, aliases, "Abrir", () => Open("ms-settings:" + page));

    private Command[] Build() =>
    [
        new("lock", "Bloquear", "Bloquear la sesión", "\uE72E", ["lock", "bloquear pc"], "Bloquear", () => Task.Run(_power.Lock)),
        new("sleep", "Suspender", "Suspender el equipo", "\uE708", ["sleep", "suspension"], "Suspender", () => Task.Run(_power.Sleep)),
        new("hibernate", "Hibernar", "Hibernar el equipo", "\uE708", ["hibernate", "hibernacion"], "Hibernar", () => Task.Run(_power.Hibernate), NeedsHibernate: true),
        new("signout", "Cerrar sesión", "Cerrar la sesión de Windows", "\uF3B1", ["sign out", "log off", "logout", "salir"], "Cerrar sesión", () => Task.Run(_power.SignOut), Destructive: true),
        new("restart", "Reiniciar", "Reiniciar el equipo", "\uE777", ["restart", "reboot"], "Reiniciar", () => Task.Run(_power.Restart), Destructive: true),
        new("shutdown", "Apagar", "Apagar el equipo", "\uE7E8", ["shutdown", "shut down", "power off", "poweroff"], "Apagar", () => Task.Run(_power.Shutdown), Destructive: true),
        new("recyclebin", "Vaciar papelera", "Eliminar todo el contenido de la papelera", "\uE74D", ["empty recycle bin", "recycle bin", "trash", "papelera de reciclaje"], "Vaciar", () => Task.Run(_power.EmptyRecycleBin), Destructive: true),

        Settings("settings", "Configuración", "", "\uE713", "settings", "ajustes", "preferences"),
        Settings("wifi", "Wi-Fi", "network-wifi", "\uE701", "wifi", "wireless", "red", "network", "internet"),
        Settings("bluetooth", "Bluetooth", "bluetooth", "\uE702", "dispositivos", "devices"),
        Settings("display", "Pantalla", "display", "\uE7F4", "display", "screen", "monitor", "resolucion", "brillo"),
        Settings("sound", "Sonido", "sound", "\uE767", "sound", "audio", "volumen", "volume"),
        Settings("personalization", "Fondo de pantalla", "personalization-background", "\uE771", "personalizacion", "personalization", "wallpaper", "background", "fondo"),
        Settings("apps", "Aplicaciones", "appsfeatures", "\uE71D", "apps", "installed apps", "programs", "desinstalar", "uninstall"),
        Settings("startupapps", "Aplicaciones de inicio", "startupapps", "\uE7B5", "startup apps", "startup", "autostart"),
        Settings("update", "Actualizaciones", "windowsupdate", "\uE895", "windows update", "update", "actualizar"),
        Settings("power", "Energía y batería", "powersleep", "\uE83F", "power", "battery", "bateria", "energia", "batterysaver"),
        Settings("storage", "Almacenamiento", "storagesense", "\uE8B7", "storage", "disk space", "disco"),
        Settings("privacy", "Privacidad", "privacy", "\uEA18", "privacy", "privacidad y seguridad"),
        Settings("mouse", "Mouse", "mousetouchpad", "\uE962", "touchpad", "raton", "cursor"),
        Settings("keyboard", "Teclado", "typing", "\uE765", "keyboard", "typing", "escritura"),
        Settings("datetime", "Fecha y hora", "dateandtime", "\uE121", "date and time", "clock", "time", "date", "reloj", "zona horaria"),
        Settings("language", "Idioma", "regionlanguage", "\uE774", "language", "region", "idioma y region"),
        Settings("notifications", "Notificaciones", "notifications", "\uEA8F", "notifications", "alerts", "avisos"),
        Settings("darkmode", "Modo oscuro", "colors", "\uE790", "dark mode", "light mode", "theme", "colores", "colors", "tema"),
        Settings("project", "Proyectar", "project", "\uEC15", "project", "cast", "second screen", "segunda pantalla"),

        new("taskmgr", "Administrador de tareas", "Ver y finalizar procesos", "\uE9D9", ["task manager", "taskmgr", "processes", "procesos"], "Abrir", () => Open("taskmgr.exe")),
        new("control", "Panel de control", "Panel de control clásico", "\uE713", ["control panel", "control"], "Abrir", () => Open("control.exe")),
        new("terminal", "Símbolo del sistema", "Terminal de línea de comandos", "\uE756", ["terminal", "cmd", "command prompt", "consola", "windows terminal", "powershell"], "Abrir", () => Open(_terminalAvailable() ? "wt.exe" : "cmd.exe")),
        new("run", "Ejecutar…", "Cuadro de diálogo Ejecutar", "\uE756", ["run", "ejecutar", "run dialog"], "Abrir", () => Open(RunDialogTarget)),
    ];

    public ValueTask<IReadOnlyList<SearchResult>> QueryAsync(Query q, CancellationToken ct)
    {
        bool prefixed = q.Prefix is not null;
        string nq = FuzzyMatcher.NormalizeQuery(q.Text);
        if (nq.Length == 0 && !prefixed) return ValueTask.FromResult<IReadOnlyList<SearchResult>>([]);

        bool canHibernate = _power.CanHibernate;
        var visible = _commands.Where(c => !c.NeedsHibernate || canHibernate);

        var list = new List<SearchResult>();
        if (nq.Length == 0)
        {
            // Todos, en orden alfabético; el score decrece para conservar ese orden.
            var sorted = visible.OrderBy(c => c.Title, StringComparer.Create(new CultureInfo("es-AR"), true)).ToList();
            for (int i = 0; i < sorted.Count; i++) list.Add(ToResult(sorted[i], 0.9 - i * 0.001));
            return ValueTask.FromResult<IReadOnlyList<SearchResult>>(list);
        }

        float min = prefixed ? 0.01f : GlobalMinScore;
        foreach (var c in visible)
        {
            float best = 0;
            foreach (var p in c.Prepared)
            {
                float s = FuzzyMatcher.Score(nq, p);
                if (s > best) best = s;
            }
            if (best >= min) list.Add(ToResult(c, best));
        }
        list.Sort((a, b) => b.Score.CompareTo(a.Score));
        return ValueTask.FromResult<IReadOnlyList<SearchResult>>(list);
    }

    private static SearchResult ToResult(Command c, double score) =>
        new("cmd:" + c.Id, c.Title, c.Subtitle, IconRef.FromGlyph(c.Glyph), SectionName, score,
        [
            new ResultAction(c.PrimaryActionTitle, new Shortcut(false, false, false, "Enter"), _ => c.Run(), c.Destructive),
        ]);
}
