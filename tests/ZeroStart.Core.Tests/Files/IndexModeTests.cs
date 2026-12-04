using System.Runtime.Versioning;
using FluentAssertions;
using ZeroStart.Core.Files;
using ZeroStart.Core.Settings;

namespace ZeroStart.Core.Tests.Files;

/// <summary>Modos de indexación (F4a): Liviano (carpetas de programas, 4 niveles) y Completo (unidades enteras).</summary>
public sealed class IndexModeTests : FilesTestBase
{
    private string Prog => Path.Combine(Tmp, "prog");
    private string Drive => Path.Combine(Tmp, "drive");

    private string Mk(string rel)
    {
        string p = Path.Combine(Tmp, rel);
        Directory.CreateDirectory(p);
        return p;
    }

    private string MkFile(string rel)
    {
        string p = Path.Combine(Tmp, rel);
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        File.WriteAllText(p, "x");
        return p;
    }

    private FilesSettings S(string mode, params string[] user) => Settings(user) with { IndexMode = mode };

    private FileIndexer New(FilesSettings s, string[] light, string[] drives) =>
        Track(new FileIndexer(Db, s, quietPeriod: TimeSpan.FromMilliseconds(150), lightRoots: () => light, driveRoots: () => drives));

    private async Task Scan(FileIndexer ix)
    {
        ix.Start();
        (await WaitIdle(ix)).Should().BeTrue();
    }

    private string? RootOf(string path)
    {
        using var c = Db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT root FROM files WHERE path = $p";
        cmd.Parameters.AddWithValue("$p", path);
        return cmd.ExecuteScalar() as string;
    }

    // ------------------------------------------------------------------ Liviano

    [Fact]
    public async Task Light_IndexesOnlyFolders_UpToFourLevels()
    {
        Mk(@"prog\Steam\steamapps\common\Game\Level5"); // Steam=1, steamapps=2, common=3, Game=4, Level5=5
        MkFile(@"prog\readme.txt");
        MkFile(@"prog\Steam\steamapps\appmanifest.acf");
        MkFile(@"prog\Steam\steamapps\common\Game\data.bin");

        await Scan(New(S(IndexModes.Light), [Prog], []));

        string P(string rel) => Path.Combine(Prog, rel);
        Paths().Should().BeEquivalentTo([P("Steam"), P(@"Steam\steamapps"), P(@"Steam\steamapps\common"), P(@"Steam\steamapps\common\Game")]);
        Scalar("SELECT COUNT(*) FROM files WHERE is_dir = 0").Should().Be(0);
        Scalar("SELECT COUNT(*) FROM files WHERE root <> '" + Prog + "'").Should().Be(0);
    }

    [Fact]
    public async Task Light_AppliesFixedAndUserExclusions_AndSkipsHiddenSystem()
    {
        foreach (var n in new[] { "$Recycle.Bin", "System Volume Information", "WindowsApps", "Windows", "ProgramData", "Recovery",
                     "PerfLogs", "Config.Msi", "windows" })
            Mk(Path.Combine("drive", n, "inner"));
        Mk(@"drive\Games\Windows"); // la exclusión fija es solo del primer nivel de la raíz
        Mk(@"drive\Games\node_modules\pkg"); // exclusión del usuario (en cualquier nivel)
        string hs = Mk(@"drive\Hidden");
        File.SetAttributes(hs, FileAttributes.Directory | FileAttributes.Hidden | FileAttributes.System);
        Mk(@"drive\Hidden\child");
        Mk(@"drive\Visible");

        await Scan(New(S(IndexModes.Light), [Drive], []));

        string P(string rel) => Path.Combine(Drive, rel);
        Paths().Should().BeEquivalentTo([P("Games"), P(@"Games\Windows"), P("Visible")]);
    }

    [Fact]
    public async Task Light_RootInsideUserRoot_IsNotIndexedTwice_UserWins()
    {
        MkFile(@"root\inner\a.txt");
        Mk(@"root\inner\sub");

        await Scan(New(S(IndexModes.Light, Root), [Path.Combine(Root, "inner")], []));

        string P(string rel) => Path.Combine(Root, rel);
        Paths().Should().BeEquivalentTo([P("inner"), P(@"inner\a.txt"), P(@"inner\sub")]);
        Scalar("SELECT COUNT(*) FROM files WHERE root <> '" + Root + "'").Should().Be(0);
    }

    [Fact]
    public async Task Light_RootEqualToUserRoot_IsDropped()
    {
        MkFile(@"root\a.txt");
        await Scan(New(S(IndexModes.Light, Root), [Root], []));
        Paths().Should().BeEquivalentTo([Path.Combine(Root, "a.txt")]);
    }

    [Fact]
    public async Task Light_UserRootInsideLightRoot_IsNotWalkedByTheLightScan()
    {
        MkFile(@"root\docs\a.txt");
        Mk(@"other\x");

        await Scan(New(S(IndexModes.Light, Root), [Tmp], []));

        string T(string rel) => Path.Combine(Tmp, rel);
        Paths().Should().Contain([T("root"), T(@"root\docs"), T(@"root\docs\a.txt"), T("other"), T(@"other\x")]);
        RootOf(T("root")).Should().Be(Tmp, "la carpeta de la raíz del usuario la agrega la liviana");
        RootOf(T(@"root\docs\a.txt")).Should().Be(Root, "el contenido es de la raíz del usuario");
        RootOf(T(@"other\x")).Should().Be(Tmp);
    }

    [Fact]
    public async Task Light_HasNoWatcher_RescanPicksUpNewFolders()
    {
        Mk(@"prog\Steam");
        var ix = New(S(IndexModes.Light), [Prog], []);
        await Scan(ix);

        Mk(@"prog\Nueva");
        await Task.Delay(800); // varios períodos de silencio del watcher: si hubiera uno, ya lo habría aplicado
        Paths().Should().NotContain(Path.Combine(Prog, "Nueva"));

        ix.Rescan();
        (await WaitIdle(ix)).Should().BeTrue();
        Paths().Should().Contain(Path.Combine(Prog, "Nueva"));
    }

    // ------------------------------------------------------------------ Completo

    [Fact]
    public async Task Full_IndexesWholeDrive_FilesAndFolders_AnyDepth_WithExclusions()
    {
        MkFile(@"drive\top.txt");
        MkFile(@"drive\a\b\c\d\e\f\deep.txt"); // más de 4 niveles
        foreach (var n in new[] { "$Recycle.Bin", "System Volume Information", "WindowsApps", "Windows", "ProgramData", "Recovery",
                     "PerfLogs", "Config.Msi" })
            MkFile(Path.Combine("drive", n, "inner.txt"));
        MkFile(@"drive\Games\Windows\ok.txt"); // fija: solo en el primer nivel
        MkFile(@"drive\Games\node_modules\pkg\x.js"); // usuario
        string hs = Mk(@"drive\Hidden");
        File.SetAttributes(hs, FileAttributes.Directory | FileAttributes.Hidden | FileAttributes.System);
        MkFile(@"drive\Hidden\child.txt");

        await Scan(New(S(IndexModes.Full), [Prog], [Drive]));

        string P(string rel) => Path.Combine(Drive, rel);
        Paths().Should().BeEquivalentTo([P("top.txt"), P("a"), P(@"a\b"), P(@"a\b\c"), P(@"a\b\c\d"), P(@"a\b\c\d\e"),
            P(@"a\b\c\d\e\f"), P(@"a\b\c\d\e\f\deep.txt"), P("Games"), P(@"Games\Windows"), P(@"Games\Windows\ok.txt")]);
        Scalar("SELECT COUNT(*) FROM files WHERE root <> '" + Drive + "'").Should().Be(0);
    }

    [Fact]
    public async Task Full_IgnoresLightRoots()
    {
        Mk(@"prog\Steam");
        MkFile(@"drive\a.txt");
        await Scan(New(S(IndexModes.Full), [Prog], [Drive]));
        Paths().Should().BeEquivalentTo([Path.Combine(Drive, "a.txt")]);
    }

    [Fact]
    public async Task Full_UserRootInsideDrive_IsNotDuplicated_AndKeepsItsOwnRoot()
    {
        MkFile(@"root\docs\a.txt");
        MkFile(@"other\b.txt");

        await Scan(New(S(IndexModes.Full, Root), [], [Tmp]));

        string T(string rel) => Path.Combine(Tmp, rel);
        Paths().Should().Contain([T("root"), T(@"root\docs"), T(@"root\docs\a.txt"), T("other"), T(@"other\b.txt")]);
        RootOf(T("root")).Should().Be(Tmp);
        RootOf(T(@"root\docs\a.txt")).Should().Be(Root, "el contenido lo cubre la raíz del usuario (con watcher)");
        RootOf(T(@"other\b.txt")).Should().Be(Tmp);
    }

    [Fact]
    public async Task Full_DriveRoot_HasNoWatcher_UserRootDoes()
    {
        MkFile(@"drive\a.txt");
        MkFile(@"root\u.txt");
        var ix = New(S(IndexModes.Full, Root), [], [Drive]);
        await Scan(ix);

        MkFile(@"drive\nuevo.txt");
        string fresh = MkFile(@"root\fresco.txt");
        (await WaitFor(() => Paths().Contains(fresh))).Should().BeTrue("la raíz del usuario sí se vigila");
        await Task.Delay(500);
        Paths().Should().NotContain(Path.Combine(Drive, "nuevo.txt"));

        ix.Rescan();
        (await WaitIdle(ix)).Should().BeTrue();
        Paths().Should().Contain(Path.Combine(Drive, "nuevo.txt"));
    }

    // ------------------------------------------------------------------ carpetas del sistema (solo Completo)

    private void BuildSystemTree()
    {
        foreach (var n in new[] { "$Recycle.Bin", "System Volume Information", "WindowsApps", "Windows", "ProgramData", "Recovery",
                     "PerfLogs", "Config.Msi" })
            MkFile(Path.Combine("drive", n, "inner.txt"));
        string hs = Mk(@"drive\Oculta");
        MkFile(@"drive\Oculta\x.txt");
        File.SetAttributes(hs, FileAttributes.Directory | FileAttributes.Hidden | FileAttributes.System);
        string hf = MkFile(@"drive\visible.txt");
        MkFile(@"drive\secreto.sys");
        File.SetAttributes(Path.Combine(Drive, "secreto.sys"), FileAttributes.Hidden | FileAttributes.System);
        MkFile(@"drive\Games\node_modules\pkg\x.js"); // exclusión del usuario: sigue valiendo
        _ = hf;
    }

    [Fact]
    public async Task Full_IncludeSystemFolders_IndexesSystemFolders_ButNotRecycleBinNorSvi_NorUserExclusions()
    {
        BuildSystemTree();
        await Scan(New(S(IndexModes.Full) with { IncludeSystemFolders = true }, [], [Drive]));

        string P(string rel) => Path.Combine(Drive, rel);
        var paths = Paths();
        paths.Should().Contain([P("Windows"), P(@"Windows\inner.txt"), P("ProgramData"), P(@"ProgramData\inner.txt"), P("Recovery"),
            P("PerfLogs"), P("Config.Msi"), P("WindowsApps"), P(@"WindowsApps\inner.txt"), P("Oculta"), P(@"Oculta\x.txt"), P("visible.txt")]);
        paths.Should().NotContain(p => p.Contains("$Recycle.Bin") || p.Contains("System Volume Information") || p.Contains("node_modules"));
        paths.Should().NotContain(P("secreto.sys"), "los archivos ocultos+sistema se siguen salteando");
    }

    [Fact]
    public async Task Full_WithoutIncludeSystemFolders_KeepsFixedExclusions()
    {
        BuildSystemTree();
        await Scan(New(S(IndexModes.Full), [], [Drive]));
        string P(string rel) => Path.Combine(Drive, rel);
        Paths().Should().BeEquivalentTo([P("visible.txt"), P("Games")]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Full_WindowsApps_InsideProgramFiles_FollowsIncludeSystemFolders(bool include)
    {
        MkFile(@"drive\Program Files\WindowsApps\app\x.txt");
        MkFile(@"drive\Program Files\Otra\y.txt");
        await Scan(New(S(IndexModes.Full) with { IncludeSystemFolders = include }, [], [Drive]));
        string wa = Path.Combine(Drive, "Program Files", "WindowsApps", "app", "x.txt");
        if (include) Paths().Should().Contain(wa);
        else Paths().Should().NotContain(p => p.Contains("WindowsApps")).And.Contain(Path.Combine(Drive, "Program Files", "Otra", "y.txt"));
    }

    [Fact]
    public async Task IncludeSystemFolders_IsIgnoredInLight()
    {
        BuildSystemTree();
        Mk(@"prog\Windows\sub");
        Mk(@"prog\Normal");
        await Scan(New(S(IndexModes.Light) with { IncludeSystemFolders = true }, [Prog], [Drive]));
        Paths().Should().BeEquivalentTo([Path.Combine(Prog, "Normal")]);
    }

    [Fact]
    public async Task TogglingIncludeSystemFolders_ReindexesAndCleansUp()
    {
        BuildSystemTree();
        var ix = New(S(IndexModes.Full), [], [Drive]);
        await Scan(ix);
        string win = Path.Combine(Drive, "Windows", "inner.txt");
        Paths().Should().NotContain(win);

        ix.ApplySettings(S(IndexModes.Full) with { IncludeSystemFolders = true });
        (await WaitIdle(ix)).Should().BeTrue();
        Paths().Should().Contain(win);

        ix.ApplySettings(S(IndexModes.Full));
        (await WaitIdle(ix)).Should().BeTrue();
        Paths().Should().NotContain(win);
    }

    [Fact]
    [SupportedOSPlatform("windows")]
    public async Task Full_IncludeSystemFolders_UnreadableFolder_IsSkippedSilently()
    {
        // Carpeta con acceso denegado (como WindowsApps sin admin): el escaneo sigue y no loguea errores.
        MkFile(@"drive\ok.txt");
        string locked = Mk(@"drive\Bloqueada");
        MkFile(@"drive\Bloqueada\secreto.txt");
        MkFile(@"drive\zzz\after.txt");
        var info = new DirectoryInfo(locked);
        var acl = info.GetAccessControl();
        var deny = new System.Security.AccessControl.FileSystemAccessRule(
            System.Security.Principal.WindowsIdentity.GetCurrent().User!,
            System.Security.AccessControl.FileSystemRights.ListDirectory | System.Security.AccessControl.FileSystemRights.ReadData,
            System.Security.AccessControl.AccessControlType.Deny);
        acl.AddAccessRule(deny);
        info.SetAccessControl(acl);
        try
        {
            var logs = new List<string>();
            var ix = Track(new FileIndexer(Db, S(IndexModes.Full) with { IncludeSystemFolders = true }, log: logs.Add,
                quietPeriod: TimeSpan.FromMilliseconds(150), lightRoots: () => [], driveRoots: () => [Drive]));
            await Scan(ix);
            Paths().Should().Contain([Path.Combine(Drive, "ok.txt"), Path.Combine(Drive, "zzz", "after.txt"), locked])
                .And.NotContain(Path.Combine(locked, "secreto.txt"));
            logs.Should().BeEmpty();
        }
        finally
        {
            acl.RemoveAccessRule(deny);
            info.SetAccessControl(acl);
        }
    }

    // ------------------------------------------------------------------ cambio de modo

    [Fact]
    public async Task SwitchingMode_ReindexesAndDropsWhatNoLongerApplies()
    {
        Mk(@"prog\Steam\steamapps");
        MkFile(@"drive\game\save.dat");
        MkFile(@"root\a.txt");
        var ix = New(S(IndexModes.Light, Root), [Prog], [Drive]);
        await Scan(ix);
        string steam = Path.Combine(Prog, "Steam", "steamapps");
        string save = Path.Combine(Drive, "game", "save.dat");
        Paths().Should().Contain(steam).And.NotContain(save);

        ix.ApplySettings(S(IndexModes.Full, Root));
        (await WaitIdle(ix)).Should().BeTrue();
        Paths().Should().Contain(save).And.NotContain(steam);

        ix.ApplySettings(S(IndexModes.Light, Root));
        (await WaitIdle(ix)).Should().BeTrue();
        Paths().Should().Contain(steam).And.NotContain(save);
        Paths().Should().Contain(Path.Combine(Root, "a.txt"));
    }

    [Fact]
    public async Task ChangedMode_BetweenSessions_RescansAtStartup()
    {
        Mk(@"prog\Steam");
        MkFile(@"drive\g.txt");
        MkFile(@"root\a.txt");
        var ix = New(S(IndexModes.Light, Root), [Prog], [Drive]);
        await Scan(ix);
        ix.Dispose();
        Paths().Should().Contain(Path.Combine(Prog, "Steam"));

        // Misma base, otro modo: la firma cambió, así que arranca con un rescan que borra lo del modo anterior.
        await Scan(New(S(IndexModes.Full, Root), [Prog], [Drive]));
        Paths().Should().Contain(Path.Combine(Drive, "g.txt")).And.NotContain(Path.Combine(Prog, "Steam"));
    }

    [Theory]
    [InlineData(null, "Light")]
    [InlineData("", "Light")]
    [InlineData("Light", "Light")]
    [InlineData("Full", "Full")]
    [InlineData("full", "Full")]
    [InlineData(" FULL ", "Full")]
    [InlineData("Todo", "Light")]
    public void IndexModes_Normalize(string? value, string expected) => IndexModes.Normalize(value).Should().Be(expected);

    [Fact]
    public void Default_ExcludesSystemDrive_AndHasProgramFiles()
    {
        var roots = LightRoots.Default();
        string sys = Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows))!;
        roots.Should().NotContain(r => string.Equals(r, sys, StringComparison.OrdinalIgnoreCase));
        string? pf = Environment.GetEnvironmentVariable("ProgramFiles");
        if (!string.IsNullOrWhiteSpace(pf)) roots.Should().Contain(pf.Trim());
    }

    [Fact]
    public void FixedDrives_IncludesTheSystemDrive_AndOnlyFixedOnes()
    {
        var drives = LightRoots.FixedDrives();
        string sys = Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows))!;
        drives.Should().Contain(d => string.Equals(d, sys, StringComparison.OrdinalIgnoreCase));
        foreach (var d in drives) new DriveInfo(d).DriveType.Should().Be(DriveType.Fixed);
    }
}
