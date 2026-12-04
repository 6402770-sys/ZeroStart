using ZeroStart.Core.Localization;
using ZeroStart.Core.Shortcuts;
using System.Diagnostics;
using System.Globalization;
using ZeroStart.Core.Search;

namespace ZeroStart.Core.Commands;

/// <summary>Comandos del sistema (energía, sesión) y atajos a Configuración de Windows. Prefijo "&gt;".</summary>
public sealed class SystemCommandsProvider : ISearchProvider
{
    public static string SectionName => L.T("Comandos", "Commands");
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

    /// <summary>
    /// Título, subtítulo y acción siguen al idioma; el título del otro idioma se suma a los alias, así cada comando se encuentra
    /// por su nombre en español y en inglés sea cual sea el idioma de la interfaz.
    /// </summary>
    private static Command Cmd(string id, string titleEs, string titleEn, string subtitleEs, string subtitleEn, string glyph,
        string[] aliases, string actionEs, string actionEn, Func<Task> run, bool Destructive = false, bool NeedsHibernate = false) =>
        new(id, L.T(titleEs, titleEn), L.T(subtitleEs, subtitleEn), glyph, [.. aliases, L.T(titleEn, titleEs)],
            L.T(actionEs, actionEn), run, Destructive, NeedsHibernate);

    private Command Settings(WindowsSetting s) =>
        new(s.Id, s.Title, s.Subtitle, s.Glyph, s.Aliases, L.T("Abrir", "Open"), () => Open(s.Uri));

    private Command[] Build() =>
    [
        Cmd("lock", "Bloquear", "Lock", "Bloquear la sesión", "Lock this PC", "\uE72E", ["lock", "bloquear pc"], "Bloquear", "Lock", () => Task.Run(_power.Lock)),
        Cmd("sleep", "Suspender", "Sleep", "Suspender el equipo", "Put the computer to sleep", "\uE708", ["sleep", "suspension", "dormir"], "Suspender", "Sleep", () => Task.Run(_power.Sleep)),
        Cmd("hibernate", "Hibernar", "Hibernate", "Hibernar el equipo", "Hibernate the computer", "\uE708", ["hibernate", "hibernacion"], "Hibernar", "Hibernate", () => Task.Run(_power.Hibernate), NeedsHibernate: true),
        Cmd("signout", "Cerrar sesión", "Sign out", "Cerrar la sesión de Windows", "Sign out of Windows", "\uF3B1", ["sign out", "log off", "logout", "salir"], "Cerrar sesión", "Sign out", () => Task.Run(_power.SignOut), Destructive: true),
        Cmd("restart", "Reiniciar", "Restart", "Reiniciar el equipo", "Restart the computer", "\uE777", ["restart", "reboot"], "Reiniciar", "Restart", () => Task.Run(_power.Restart), Destructive: true),
        Cmd("shutdown", "Apagar", "Shut down", "Apagar el equipo", "Shut down the computer", "\uE7E8", ["shutdown", "shut down", "power off", "poweroff"], "Apagar", "Shut down", () => Task.Run(_power.Shutdown), Destructive: true),
        Cmd("recyclebin", "Vaciar papelera", "Empty Recycle Bin", "Eliminar todo el contenido de la papelera", "Delete everything in the Recycle Bin", "\uE74D", ["empty recycle bin", "recycle bin", "trash", "papelera de reciclaje", "papelera"], "Vaciar", "Empty", () => Task.Run(_power.EmptyRecycleBin), Destructive: true),

        .. WindowsSettingsCatalog.All.Select(Settings),

        Cmd("taskmgr", "Administrador de tareas", "Task Manager", "Ver y finalizar procesos", "View and end processes", "\uE9D9", ["task manager", "taskmgr", "processes", "procesos"], "Abrir", "Open", () => Open("taskmgr.exe")),
        Cmd("control", "Panel de control", "Control Panel", "Panel de control clásico", "Classic Control Panel", "\uE713", ["control panel", "control"], "Abrir", "Open", () => Open("control.exe")),
        Cmd("terminal", "Símbolo del sistema", "Command Prompt", "Terminal de línea de comandos", "Command-line terminal", "\uE756", ["terminal", "cmd", "command prompt", "consola", "windows terminal", "powershell"], "Abrir", "Open", () => Open(_terminalAvailable() ? "wt.exe" : "cmd.exe")),
        Cmd("run", "Ejecutar…", "Run…", "Cuadro de diálogo Ejecutar", "Run dialog", "\uE756", ["run", "ejecutar", "run dialog"], "Abrir", "Open", () => Open(RunDialogTarget)),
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
            var sorted = visible.OrderBy(c => c.Title, StringComparer.Create(L.Culture, true)).ToList();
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
