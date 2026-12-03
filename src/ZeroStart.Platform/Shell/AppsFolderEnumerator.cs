using Windows.Win32;
using Windows.Win32.UI.Shell;

namespace ZeroStart.Platform.Shell;

/// <summary>Una entrada de shell:AppsFolder. <see cref="ParsingName"/> sirve para lanzar (shell:AppsFolder\…) y para el ícono.</summary>
/// <param name="Name">Nombre visible.</param>
/// <param name="ParsingName">Nombre de parsing relativo (= AUMID en MSIX y en la mayoría de los accesos Win32).</param>
/// <param name="Aumid">PKEY_AppUserModel_ID si existe.</param>
/// <param name="TargetPath">Exe del acceso directo (Win32) si se pudo resolver.</param>
/// <param name="IsPackaged">App MSIX/UWP (AUMID "PackageFamilyName!AppId").</param>
public sealed record ShellApp(string Name, string ParsingName, string? Aumid, string? TargetPath, bool IsPackaged);

/// <summary>
/// Enumera shell:AppsFolder (Win32 + MSIX) con IShellItem. Debe correr en un hilo STA: usar
/// <see cref="EnumerateAsync"/>, que lo hace en un hilo descartable.
/// </summary>
public static unsafe class AppsFolderEnumerator
{
    // Entradas que no son apps (desinstaladores, ayuda, documentación). Tabla chica y fácil de ampliar.
    private static readonly string[] NameFragments =
    [
        "uninstall", "desinstal", "readme", "leeme", "léeme", "user guide", "manual de usuario", "release notes",
        "license agreement", "acuerdo de licencia", "documentation", "documentación", "documentacion",
    ];
    private static readonly string[] TargetExtensions = [".chm", ".url", ".html", ".htm", ".txt", ".pdf", ".rtf", ".md", ".hlp", ".mht"];

    // GUIDs de carpetas conocidas que aparecen como prefijo de ParsingName en accesos Win32 sin AUMID.
    private static readonly (Guid Id, Func<string> Path)[] KnownFolders =
    [
        (new Guid("6D809377-6AF0-444B-8957-A3773F02200E"), () => Environment.GetEnvironmentVariable("ProgramW6432") ?? Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)),
        (new Guid("7C5A40EF-A0FB-4BFC-874A-C0F2E0B9FA8E"), () => Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)),
        (new Guid("1AC14E77-02E7-4E5D-B744-2EB1AE5198B7"), () => Environment.SystemDirectory),
        (new Guid("F38BF404-1D43-42F2-9305-67DE0B28FC23"), () => Environment.GetFolderPath(Environment.SpecialFolder.Windows)),
    ];

    public static Task<IReadOnlyList<ShellApp>> EnumerateAsync() =>
        StaWorker.RunOnNewThread<IReadOnlyList<ShellApp>>(Enumerate, "ZeroStart.AppsFolder");

    /// <summary>Hilo STA con COM inicializado obligatorio.</summary>
    public static IReadOnlyList<ShellApp> Enumerate()
    {
        var result = new List<ShellApp>(256);
        IShellItem* folder = null;
        IEnumShellItems* en = null;
        try
        {
            PInvoke.SHCreateItemFromParsingName("shell:AppsFolder", null, out folder).ThrowOnFailure();
            Guid bhid = PInvoke.BHID_EnumItems;
            Guid iid = IEnumShellItems.IID_Guid;
            folder->BindToHandler(null, &bhid, &iid, (void**)&en);

            while (true)
            {
                IShellItem* item = null;
                uint fetched = 0;
                en->Next(1, &item, &fetched);
                if (fetched == 0 || item is null) break;
                try
                {
                    var app = Read(item);
                    if (app is not null) result.Add(app);
                }
                catch (System.Runtime.InteropServices.COMException) { /* item roto: se ignora */ }
                finally { item->Release(); }
            }
        }
        finally
        {
            if (en is not null) en->Release();
            if (folder is not null) folder->Release();
        }
        return result;
    }

    private static ShellApp? Read(IShellItem* item)
    {
        string? name = ShellStrings.DisplayName(item, SIGDN.SIGDN_NORMALDISPLAY);
        string? parsing = ShellStrings.DisplayName(item, SIGDN.SIGDN_PARENTRELATIVEPARSING);
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrEmpty(parsing)) return null;

        string? aumid = null, target = null;
        IShellItem2* item2 = null;
        if (item->QueryInterface(out item2).Succeeded && item2 is not null)
        {
            try
            {
                aumid = ShellStrings.Property(item2, PInvoke.PKEY_AppUserModel_ID);
                target = ShellStrings.Property(item2, PInvoke.PKEY_Link_TargetParsingPath);
            }
            finally { item2->Release(); }
        }

        bool packaged = (aumid ?? parsing).Contains('!');
        if (packaged) target = null;
        else target = NormalizeTarget(target) ?? TargetFromParsingName(parsing);

        if (IsNotAnApp(name, parsing, packaged, target)) return null;
        return new ShellApp(name, parsing, aumid, target, packaged);
    }

    internal static bool IsNotAnApp(string name, string parsing, bool packaged, string? target)
    {
        // Accesos web (Git FAQs, Node.js website…): http/https no son apps. steam:// (juegos) sí.
        if (parsing.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || parsing.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            return true;
        if (!packaged)
        {
            foreach (var f in NameFragments)
                if (name.Contains(f, StringComparison.OrdinalIgnoreCase)) return true;
        }
        if (target is not null)
        {
            string ext = Path.GetExtension(target);
            foreach (var e in TargetExtensions)
                if (ext.Equals(e, StringComparison.OrdinalIgnoreCase)) return true;
            // Instaladores/desinstaladores típicos por nombre de archivo.
            string file = Path.GetFileNameWithoutExtension(target);
            if (file.StartsWith("unins", StringComparison.OrdinalIgnoreCase) || file.Equals("uninstall", StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private static string? NormalizeTarget(string? t)
    {
        if (string.IsNullOrWhiteSpace(t)) return null;
        t = Environment.ExpandEnvironmentVariables(t.Trim().Trim('"'));
        return Path.IsPathRooted(t) ? t : null;
    }

    /// <summary>"{GUID}\7-Zip\7zFM.exe" → ruta completa (accesos Win32 sin AUMID).</summary>
    private static string? TargetFromParsingName(string parsing)
    {
        if (parsing.Length < 40 || parsing[0] != '{') return null;
        int close = parsing.IndexOf('}');
        if (close != 37 || !Guid.TryParse(parsing.AsSpan(0, 38), out var g)) return null;
        foreach (var (id, path) in KnownFolders)
            if (id == g) return Path.Combine(path(), parsing[(close + 2)..]);
        return null;
    }
}
