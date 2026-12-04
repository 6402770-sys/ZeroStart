using FluentAssertions;
using ZeroStart.Core.Apps;
using ZeroStart.Core.Search;
using ZeroStart.Core.Settings;
using ZeroStart.Core.Tests.Files;

namespace ZeroStart.Core.Tests.Apps;

/// <summary>Acciones de apps de F5c: grupos, orden y qué cambia entre Win32 con .lnk/.exe y apps de la Store (MSIX).</summary>
public sealed class AppActionsTests
{
    private sealed class Launcher : IAppLauncher
    {
        public Task LaunchAsync(AppEntry app, bool runAsAdmin = false) => Task.CompletedTask;
        public Task OpenLocationAsync(AppEntry app) => Task.CompletedTask;
        public Task UninstallAsync(AppEntry app) => Task.CompletedTask;
    }

    private sealed class SettingsLauncher : ISettingsLauncher
    {
        public void Open(SettingsPage page = SettingsPage.General, string? appId = null) { }
    }

    private sealed class Clip : ZeroStart.Core.Clipboard.IClipboardWriter
    {
        public List<string> Texts { get; } = [];
        public Task SetTextAsync(string text) { Texts.Add(text); return Task.CompletedTask; }
    }

    private static AppEntry App(string name, string? target = null, bool packaged = false) =>
        new("app:" + name, name, "Otros", IconRef.FromAumid(name), PreparedText.Create(name), target, packaged);

    private readonly FakeShell _shell = new();
    private readonly FakeHost _host = new();
    private readonly Clip _clip = new();

    private IReadOnlyList<ResultAction> Build(AppEntry app) =>
        AppsProvider.BuildActions(app, new Launcher(), new SettingsLauncher(), null, _shell, _clip);

    [Fact]
    public void Win32App_HasTheCurrentActionsPlusTheNewOnes_InGroups()
    {
        var a = Build(App("7-Zip", @"C:\Program Files\7-Zip\7zFM.exe"));
        a.Select(x => x.Title).Should().Equal("Abrir", "Ejecutar como administrador", "Abrir ubicación del archivo",
            "Mover a categoría…", "Copiar como ruta de acceso", "Crear acceso directo", "Desinstalar", "Propiedades", "Mostrar más opciones");
        a.Select(x => x.Group).Should().Equal(0, 0, 0, 1, 2, 2, 2, 3, 3);
        a.Where(x => x.Destructive).Select(x => x.Title).Should().Equal("Desinstalar");
    }

    [Fact]
    public void Win32AppWithoutExe_StillGetsLnkActions_ButNoAdminOrLocation()
    {
        var a = Build(App("Steam Game"));
        a.Select(x => x.Title).Should().Equal("Abrir", "Mover a categoría…", "Copiar como ruta de acceso", "Crear acceso directo",
            "Desinstalar", "Propiedades", "Mostrar más opciones");
    }

    [Fact]
    public void StoreApp_OnlyHasTheCurrentActions_NothingFromFiles()
    {
        var a = Build(App("Calculadora", packaged: true));
        a.Select(x => x.Title).Should().Equal("Abrir", "Mover a categoría…", "Desinstalar");
        a[1].Shortcut.Should().Be(new Shortcut(true, false, false, "M")); // Ctrl+Enter sigue siendo "Mover" (la segunda)
    }

    [Fact]
    public void WithoutShell_KeepsTheOldList()
    {
        AppsProvider.BuildActions(App("X", @"C:\x.exe"), new Launcher()).Select(x => x.Title)
            .Should().Equal("Abrir", "Ejecutar como administrador", "Abrir ubicación del archivo", "Desinstalar");
    }

    [Fact]
    public async Task CopyPath_UsesTheExe_OrTheLnkWhenThereIsNone()
    {
        await Build(App("7-Zip", @"C:\Program Files\7-Zip\7zFM.exe")).Single(x => x.Title == "Copiar como ruta de acceso")
            .Execute(new ActionContext(_host));
        _clip.Texts.Should().Equal(@"C:\Program Files\7-Zip\7zFM.exe");

        _shell.StartMenuLink = @"C:\Menu\Steam Game.lnk";
        await Build(App("Steam Game")).Single(x => x.Title == "Copiar como ruta de acceso").Execute(new ActionContext(_host));
        _clip.Texts.Should().Equal(@"C:\Program Files\7-Zip\7zFM.exe", @"C:\Menu\Steam Game.lnk");
    }

    [Fact]
    public async Task Properties_AndMoreOptions_GoToTheStartMenuLnk()
    {
        _shell.StartMenuLink = @"C:\Menu\7-Zip.lnk";
        var a = Build(App("7-Zip", @"C:\Program Files\7-Zip\7zFM.exe"));
        await a.Single(x => x.Title == "Propiedades").Execute(new ActionContext(_host));
        await a.Single(x => x.Title == "Mostrar más opciones").Execute(new ActionContext(_host));
        _shell.Calls.Should().Equal(@"props:C:\Menu\7-Zip.lnk");
        _host.Menus.Should().Equal(@"C:\Menu\7-Zip.lnk");
        a.Single(x => x.Title == "Mostrar más opciones").After.Should().Be(AfterAction.Stay);
    }

    [Fact]
    public async Task Properties_FallBackToTheExe_WhenThereIsNoLnk()
    {
        var a = Build(App("7-Zip", @"C:\Program Files\7-Zip\7zFM.exe"));
        await a.Single(x => x.Title == "Propiedades").Execute(new ActionContext(_host));
        _shell.Calls.Should().Equal(@"props:C:\Program Files\7-Zip\7zFM.exe");
    }

    [Fact]
    public async Task CreateShortcut_ForAnApp_TargetsTheExeAndNotifies()
    {
        var a = Build(App("7-Zip", @"C:\Program Files\7-Zip\7zFM.exe"));
        await a.Single(x => x.Title == "Crear acceso directo").Execute(new ActionContext(_host));
        _shell.Calls.Should().Equal(@"shortcut:C:\Program Files\7-Zip\7zFM.exe|7-Zip");
        _host.Notices.Should().Equal("Acceso directo creado en el Escritorio.");
    }
}
