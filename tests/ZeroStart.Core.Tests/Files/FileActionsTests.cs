using System.Diagnostics;
using FluentAssertions;
using ZeroStart.Core.Files;
using ZeroStart.Core.Search;
using ZeroStart.Core.Shortcuts;

namespace ZeroStart.Core.Tests.Files;

public sealed class FileActionsTests : FilesTestBase
{
    private readonly FakeShell _shell = new();
    private readonly FakeHost _host = new();
    private readonly FakeClipboard _clip = new();
    private readonly List<ProcessStartInfo> _started = [];

    private FileActions Actions(bool withShell = true) =>
        new(Db, _clip, psi => { lock (_started) _started.Add(psi); }, null, withShell ? _shell : null);

    private static string[] Titles(IReadOnlyList<ResultAction> a) => a.Select(x => x.Title).ToArray();

    [Fact]
    public void TextFile_FollowsWindowsMenuOrderAndGroups()
    {
        var a = Actions().Build(@"C:\Users\x\notes.txt", isDir: false);
        Titles(a).Should().Equal("Abrir", "Abrir con…", "Abrir ubicación del archivo", "Editar en el Bloc de notas",
            "Copiar como ruta de acceso", "Copiar", "Cortar",
            "Cambiar nombre", "Crear acceso directo", "Eliminar",
            "Propiedades", "Mostrar más opciones");
        a.Select(x => x.Group).Should().Equal(0, 0, 0, 0, 1, 1, 1, 2, 2, 2, 3, 3);
        a.Select(x => x.Group).Should().BeInAscendingOrder();
    }

    [Fact]
    public void Executable_AddsRunAsAdmin_AndNoNotepad()
    {
        var a = Actions().Build(@"C:\tools\app.exe", isDir: false);
        Titles(a).Should().Equal("Abrir", "Ejecutar como administrador", "Abrir con…", "Abrir ubicación del archivo",
            "Copiar como ruta de acceso", "Copiar", "Cortar", "Cambiar nombre", "Crear acceso directo", "Eliminar",
            "Propiedades", "Mostrar más opciones");
    }

    [Theory]
    [InlineData(".exe", true, false)]
    [InlineData(".MSI", true, false)]
    [InlineData(".bat", true, true)]
    [InlineData(".cmd", true, true)]
    [InlineData(".ps1", true, true)]
    [InlineData(".lnk", true, false)]
    [InlineData(".txt", false, true)]
    [InlineData(".log", false, true)]
    [InlineData(".md", false, true)]
    [InlineData(".ini", false, true)]
    [InlineData(".cfg", false, true)]
    [InlineData(".conf", false, true)]
    [InlineData(".json", false, true)]
    [InlineData(".xml", false, true)]
    [InlineData(".yaml", false, true)]
    [InlineData(".yml", false, true)]
    [InlineData(".csv", false, true)]
    [InlineData(".reg", false, true)]
    [InlineData(".config", false, true)]
    [InlineData(".docx", false, false)]
    [InlineData(".png", false, false)]
    [InlineData("", false, false)]
    public void ExtensionRules(string ext, bool admin, bool notepad)
    {
        var titles = Titles(Actions().Build(@"C:\x\file" + ext, isDir: false));
        titles.Contains("Ejecutar como administrador").Should().Be(admin);
        titles.Contains("Editar en el Bloc de notas").Should().Be(notepad);
    }

    [Fact]
    public void Folder_HasItsOwnList_WithTerminalOnlyIfAvailable()
    {
        var a = Actions().Build(@"C:\Users\x\Projects", isDir: true);
        Titles(a).Should().Equal("Abrir", "Explorar en ZeroStart", "Abrir en Terminal", "Copiar como ruta de acceso", "Copiar", "Cortar",
            "Cambiar nombre", "Anclar a Acceso rápido", "Crear acceso directo", "Eliminar", "Propiedades", "Mostrar más opciones");
        a.Select(x => x.Group).Should().Equal(0, 0, 0, 1, 1, 1, 2, 2, 2, 2, 3, 3);

        _shell.TerminalAvailable = false;
        Titles(Actions().Build(@"C:\Users\x\Projects", isDir: true)).Should().NotContain("Abrir en Terminal")
            .And.NotContain("Abrir ubicación del archivo").And.NotContain("Abrir con…");
    }

    [Fact]
    public void WithoutShell_OnlyTheActionsThatDoNotNeedIt()
    {
        Titles(Actions(withShell: false).Build(@"C:\x\a.txt", false)).Should().Equal("Abrir", "Abrir con…",
            "Abrir ubicación del archivo", "Editar en el Bloc de notas", "Copiar como ruta de acceso", "Cambiar nombre");
        Titles(Actions(withShell: false).Build(@"C:\x\dir", true)).Should().Equal("Abrir", "Explorar en ZeroStart", "Copiar como ruta de acceso", "Cambiar nombre");
    }

    [Fact]
    public void Delete_IsTheOnlyDestructive_AndRefreshesAfterwards()
    {
        var a = Actions().Build(@"C:\x\a.txt", false);
        a.Where(x => x.Destructive).Select(x => x.Title).Should().Equal("Eliminar");
        a.Single(x => x.Title == "Eliminar").After.Should().Be(AfterAction.Refresh);
        a.Single(x => x.Title == "Cambiar nombre").After.Should().Be(AfterAction.Refresh);
        a.Single(x => x.Title == "Cambiar nombre").Edit.Should().NotBeNull();
        a.Single(x => x.Title == "Crear acceso directo").After.Should().Be(AfterAction.Stay);
        a.Single(x => x.Title == "Mostrar más opciones").After.Should().Be(AfterAction.Stay);
        a.Single(x => x.Title == "Abrir").After.Should().Be(AfterAction.Hide);
    }

    [Fact]
    public void DefaultShortcuts()
    {
        var a = Actions().Build(@"C:\x\a.txt", false);
        Shortcut? S(string t) => a.Single(x => x.Title == t).Shortcut;
        S("Abrir").Should().Be(new Shortcut(false, false, false, "Enter"));
        S("Cambiar nombre").Should().Be(new Shortcut(false, false, false, "F2"));
        S("Propiedades").Should().Be(new Shortcut(false, false, true, "Enter"));
        S("Eliminar").Should().Be(new Shortcut(true, true, false, "Delete"));
        S("Mostrar más opciones").Should().Be(new Shortcut(false, true, false, "F10"));
        S("Copiar como ruta de acceso").Should().Be(new Shortcut(true, true, false, "C"));
        S("Abrir ubicación del archivo").Should().Be(new Shortcut(true, false, false, "O"));
        foreach (var t in new[] { "Copiar", "Cortar", "Abrir con…", "Editar en el Bloc de notas", "Crear acceso directo" })
            S(t).Should().BeNull(t + " sin atajo por defecto");
        // Nada de Ctrl+C/X/V/A/Z, Supr ni Retroceso solos (son de la caja de texto).
        a.Where(x => x.Shortcut is { } s && !s.Ctrl && !s.Alt && !s.Shift)
            .Select(x => x.Shortcut!.Key).Should().BeEquivalentTo(["Enter", "F2"]);
    }

    [Fact]
    public void OpenLocation_IsTheSecondaryAction_ForFiles()
    {
        var a = Actions().Build(@"C:\x\a.exe", false);
        a.Where(x => x.Secondary).Select(x => x.Title).Should().Equal("Abrir ubicación del archivo");
    }

    [Fact]
    public async Task Actions_RunTheRightThings()
    {
        string path = @"C:\Users\x\My Docs\run me.ps1";
        var a = Actions().Build(path, false);
        var ctx = new ActionContext(_host);
        ResultAction A(string t) => a.Single(x => x.Title == t);

        await A("Ejecutar como administrador").Execute(ctx);
        await A("Editar en el Bloc de notas").Execute(ctx);
        await A("Copiar como ruta de acceso").Execute(ctx);
        await A("Copiar").Execute(ctx);
        await A("Cortar").Execute(ctx);
        await A("Propiedades").Execute(ctx);
        await A("Mostrar más opciones").Execute(ctx);

        _started[0].FileName.Should().Be(path);
        _started[0].Verb.Should().Be("runas");
        _started[0].UseShellExecute.Should().BeTrue();
        _started[1].FileName.Should().Be("notepad.exe");
        _started[1].Arguments.Should().Be($"\"{path}\"");
        _clip.Texts.Should().Equal(path);
        _shell.Calls.Should().Equal("copy:" + path, "cut:" + path, "props:" + path);
        _host.Menus.Should().Equal(path);
    }

    [Fact]
    public async Task OpenInTerminal_UsesWtWithDirectory_AndEscapesTrailingBackslash()
    {
        var a = Actions().Build(@"C:\Users\x\Projects", true);
        await a.Single(x => x.Title == "Abrir en Terminal").Execute(new ActionContext());
        _started[0].FileName.Should().Be("wt.exe");
        _started[0].Arguments.Should().Be("-d \"C:\\Users\\x\\Projects\"");

        FileActions.OpenInTerminal(@"C:\").Arguments.Should().Be("-d \"C:\\\\\"");
    }

    [Fact]
    public async Task PinToQuickAccess_OnlyFolders()
    {
        await Actions().Build(@"C:\x\dir", true).Single(x => x.Title == "Anclar a Acceso rápido").Execute(new ActionContext());
        _shell.Calls.Should().Equal(@"pinhome:C:\x\dir");
    }

    [Fact]
    public async Task CreateShortcut_NotifiesOnDesktop()
    {
        var a = Actions().Build(@"C:\x\Report.docx", false);
        await a.Single(x => x.Title == "Crear acceso directo").Execute(new ActionContext(_host));
        _shell.Calls.Should().Equal(@"shortcut:C:\x\Report.docx|Report.docx");
        _host.Notices.Should().Equal("Acceso directo creado en el Escritorio.");
    }

    [Fact]
    public async Task Delete_RecyclesAndRemovesFromIndex_AndReportsFailure()
    {
        string path = @"C:\Users\x\gone.txt";
        InsertRow(path);
        InsertRow(@"C:\Users\x\kept.txt");
        var a = Actions().Build(path, false);
        await a.Single(x => x.Title == "Eliminar").Execute(new ActionContext(_host));
        _shell.Calls.Should().Equal("recycle:" + path);
        Paths().Should().Equal(@"C:\Users\x\kept.txt");

        _shell.RecycleFails = new IOException("acceso denegado");
        await Actions().Build(@"C:\Users\x\kept.txt", false).Single(x => x.Title == "Eliminar").Execute(new ActionContext(_host));
        Paths().Should().BeEquivalentTo([@"C:\Users\x\kept.txt"], "si no se pudo enviar a la Papelera, el índice queda igual");
        _host.Notices.Should().ContainSingle().Which.Should().Contain("No se pudo enviar a la Papelera").And.Contain("acceso denegado");
    }

    [Fact]
    public void Rename_Edit_StartsWithNameWithoutExtensionSelected()
    {
        var edit = Actions().Build(@"C:\x\report final.docx", false).Single(x => x.Title == "Cambiar nombre").Edit!;
        edit.Text.Should().Be("report final.docx");
        (edit.SelectStart, edit.SelectLength).Should().Be((0, "report final".Length));

        var dir = Actions().Build(@"C:\x\My.Folder", true).Single(x => x.Title == "Cambiar nombre").Edit!;
        (dir.SelectStart, dir.SelectLength).Should().Be((0, "My.Folder".Length));
    }

    [Fact]
    public async Task Rename_Commit_RenamesOnDisk_AndUpdatesTheIndexWithoutWatcher()
    {
        string old = Touch(@"docs\old name.txt");
        string neu = Path.Combine(Root, "docs", "new name.txt");
        InsertRow(old, root: Root);
        var edit = Actions().Build(old, false).Single(x => x.Title == "Cambiar nombre").Edit!;

        (await edit.Commit("new name.txt")).Should().BeNull();

        File.Exists(old).Should().BeFalse();
        File.Exists(neu).Should().BeTrue();
        Paths().Should().Equal(neu);
        // El FTS también quedó al día: se encuentra por el nombre nuevo y no por el viejo.
        var provider = new FilesProvider(Db, _clip, null, null, _shell);
        (await provider.QueryAsync(new Query("new name", "new name"), CancellationToken.None)).Should().ContainSingle()
            .Which.Id.Should().Be("file:" + neu);
        (await provider.QueryAsync(new Query("old name", "old name"), CancellationToken.None)).Should().BeEmpty();
    }

    [Fact]
    public async Task Rename_Commit_ReturnsErrors_AndKeepsEverythingIntact()
    {
        string a = Touch("a.txt");
        string b = Touch("b.txt");
        InsertRow(a, root: Root);
        var edit = Actions().Build(a, false).Single(x => x.Title == "Cambiar nombre").Edit!;

        (await edit.Commit("b.txt")).Should().Be("Ya existe un archivo con ese nombre.");
        (await edit.Commit("b?.txt")).Should().Be(FileRename.InvalidCharsMessage);
        (await edit.Commit("   ")).Should().Be("Escribí un nombre.");
        File.Exists(a).Should().BeTrue();
        File.Exists(b).Should().BeTrue();
        Paths().Should().Equal(a);
    }

    [Fact]
    public async Task Rename_Folder_UpdatesChildrenPathsAndDirs()
    {
        string dir = Path.Combine(Root, "proj");
        Directory.CreateDirectory(Path.Combine(dir, "sub"));
        File.WriteAllText(Path.Combine(dir, "sub", "f.txt"), "x");
        InsertRow(dir, isDir: true, root: Root);
        InsertRow(Path.Combine(dir, "sub"), isDir: true, root: Root);
        InsertRow(Path.Combine(dir, "sub", "f.txt"), root: Root);
        InsertRow(Path.Combine(Root, "proj2", "x.txt"), root: Root); // vecino con el mismo prefijo: no se toca

        var edit = Actions().Build(dir, true).Single(x => x.Title == "Cambiar nombre").Edit!;
        (await edit.Commit("renamed")).Should().BeNull();

        string nd = Path.Combine(Root, "renamed");
        Paths().Should().BeEquivalentTo([nd, Path.Combine(nd, "sub"), Path.Combine(nd, "sub", "f.txt"), Path.Combine(Root, "proj2", "x.txt")]);
        using var c = Db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT dir FROM files WHERE name = 'f.txt'";
        cmd.ExecuteScalar().Should().Be(Path.Combine(nd, "sub"));
        cmd.CommandText = "SELECT dir FROM files WHERE name = 'sub'";
        cmd.ExecuteScalar().Should().Be(nd);
    }

    [Fact]
    public async Task ProviderResults_IncludeFolderActionsForIndexedFolders()
    {
        InsertRow(@"C:\Users\x\Projects", isDir: true);
        InsertRow(@"C:\Users\x\projects.txt");
        var res = await new FilesProvider(Db, _clip, null, null, _shell).QueryAsync(new Query("/projects", "projects", SearchPrefixes.Files), CancellationToken.None);
        Titles(res.Single(r => r.Title == "Projects").Actions).Should().Contain("Abrir en Terminal").And.NotContain("Abrir con…");
        Titles(res.Single(r => r.Title == "projects.txt").Actions).Should().Contain("Abrir con…").And.NotContain("Abrir en Terminal");
    }

    [Fact]
    public async Task Explore_IsOnlyForFolders_RunsThroughTheHost_AndTabIsItsDefaultShortcut()
    {
        Actions().Build(@"C:\a.txt", false).Select(x => x.Title).Should().NotContain(FileActions.ExploreTitle);
        var explore = Actions().Build(@"C:\dir", true).Single(x => x.Title == FileActions.ExploreTitle);
        explore.Shortcut.Should().Be(new Shortcut(false, false, false, "Tab"));
        explore.After.Should().Be(AfterAction.Stay);
        await explore.Execute(new ActionContext(_host));
        _host.Explored.Should().Equal(@"C:\dir");
        await explore.Execute(new ActionContext(null)); // sin launcher: no hace nada ni falla

        // En el Inicio (archivos recientes) Tab cambia de zona: la acción queda sin atajo.
        Actions().Build(@"C:\dir", true, exploreShortcut: false).Single(x => x.Title == FileActions.ExploreTitle).Shortcut.Should().BeNull();
    }
}

public sealed class FileRenameTests
{
    [Theory]
    [InlineData("report.docx")]
    [InlineData("a")]
    [InlineData(".gitignore")]
    [InlineData("name with spaces & (parens).txt")]
    [InlineData("ñandú.txt")]
    [InlineData("a.b.c")]
    public void ValidNames(string name) => FileRename.ValidateName(name).Should().BeNull();

    [Theory]
    [InlineData("a\\b")]
    [InlineData("a/b")]
    [InlineData("a:b")]
    [InlineData("a*b")]
    [InlineData("a?b")]
    [InlineData("a\"b")]
    [InlineData("a<b")]
    [InlineData("a>b")]
    [InlineData("a|b")]
    [InlineData("a\tb")]
    public void InvalidChars(string name) => FileRename.ValidateName(name).Should().Be(FileRename.InvalidCharsMessage);

    [Theory]
    [InlineData("", "Escribí un nombre.")]
    [InlineData("   ", "Escribí un nombre.")]
    [InlineData(".", "Ese nombre no es válido.")]
    [InlineData("..", "Ese nombre no es válido.")]
    [InlineData("name.", "punto ni en espacio")]
    [InlineData("name ", "punto ni en espacio")]
    [InlineData("CON", "reservado")]
    [InlineData("nul.txt", "reservado")]
    [InlineData("com1", "reservado")]
    public void OtherErrors(string name, string part) => FileRename.ValidateName(name).Should().Contain(part);

    [Fact]
    public void TooLong() => FileRename.ValidateName(new string('a', 256)).Should().Contain("largo");

    [Theory]
    [InlineData("report.docx", false, 0, 6)]
    [InlineData("archive.tar.gz", false, 0, 11)]
    [InlineData(".gitignore", false, 0, 10)]
    [InlineData("noext", false, 0, 5)]
    [InlineData("My.Folder", true, 0, 9)]
    public void NameSelection_ExcludesExtension(string name, bool dir, int start, int length) =>
        FileRename.NameSelection(name, dir).Should().Be((start, length));
}
