using FluentAssertions;
using ZeroStart.Core.Appearance;
using ZeroStart.Core.Settings;

namespace ZeroStart.Core.Tests.Appearance;

public class ThemeSyncTests
{
    private static GeneralSettings G(string theme = "System", string backdrop = "Solid") =>
        new() { Theme = theme, Backdrop = backdrop };

    private static ZeroTheme F(ZeroThemeMode mode = ZeroThemeMode.System, BackdropKind backdrop = BackdropKind.Solid, string accent = "System") =>
        new() { Mode = mode, Backdrop = backdrop, Accent = accent };

    // --- Arranque ---

    [Fact]
    public void Startup_NoFile_CreatesItFromSettings_WithSystemAccent()
    {
        var plan = ThemeSync.AtStartup(ThemeFileStatus.Missing, ZeroTheme.Default, G("Dark", "Mica"));
        plan.WriteFile.Should().Be(F(ZeroThemeMode.Dark, BackdropKind.Mica, "System"));
        plan.SetTheme.Should().BeNull();
        plan.SetBackdrop.Should().BeNull();
        plan.Accent.Should().Be("System");
    }

    [Fact]
    public void Startup_ValidFile_WinsOverSettings_AndDoesNotWrite()
    {
        var plan = ThemeSync.AtStartup(ThemeFileStatus.Ok, F(ZeroThemeMode.Light, BackdropKind.Acrylic, "#336699"), G("Dark", "Solid"));
        plan.SetTheme.Should().Be("Light");
        plan.SetBackdrop.Should().Be("Acrylic");
        plan.WriteFile.Should().BeNull();
        plan.Accent.Should().Be("#336699");
    }

    [Fact]
    public void Startup_ValidFileEqualToSettings_IsNoOp_ButAppliesAccent()
    {
        var plan = ThemeSync.AtStartup(ThemeFileStatus.Ok, F(ZeroThemeMode.Dark, BackdropKind.Mica, "#336699"), G("Dark", "Mica"));
        plan.IsNoOp.Should().BeTrue();
        plan.Accent.Should().Be("#336699");
    }

    [Fact]
    public void Startup_OnlyOneFieldDiffers_OnlyThatOneChanges()
    {
        var plan = ThemeSync.AtStartup(ThemeFileStatus.Ok, F(ZeroThemeMode.Dark, BackdropKind.Mica), G("Dark", "Solid"));
        plan.SetTheme.Should().BeNull();
        plan.SetBackdrop.Should().Be("Mica");
    }

    [Fact]
    public void Startup_CorruptFile_TouchesNothing_AndUsesWindowsAccent()
    {
        var plan = ThemeSync.AtStartup(ThemeFileStatus.Invalid, ZeroTheme.Default, G("Dark", "Mica"));
        plan.IsNoOp.Should().BeTrue();
        plan.Accent.Should().Be("System");
    }

    [Fact]
    public void Startup_SettingsWithUnknownValues_CountAsDefaults()
    {
        // "Foo" y "Bar" equivalen a System y Solid: un archivo System/Solid no cambia nada.
        ThemeSync.AtStartup(ThemeFileStatus.Ok, F(), G("Foo", "Bar")).IsNoOp.Should().BeTrue();
        // "dark" en minúscula no lo entiende ThemeService (cuenta como System): el archivo Dark lo corrige.
        ThemeSync.AtStartup(ThemeFileStatus.Ok, F(ZeroThemeMode.Dark), G("dark")).SetTheme.Should().Be("Dark");
        ThemeSync.AtStartup(ThemeFileStatus.Missing, ZeroTheme.Default, G("Foo", "Bar")).WriteFile.Should().Be(F());
    }

    // --- Cambio desde ZeroStart ---

    [Fact]
    public void SettingsChanged_ThemeDiffers_WritesFile_KeepingAccent()
    {
        var plan = ThemeSync.OnSettingsChanged(ThemeFileStatus.Ok, F(ZeroThemeMode.System, BackdropKind.Mica, "#336699"), G("Dark", "Mica"));
        plan.WriteFile.Should().Be(F(ZeroThemeMode.Dark, BackdropKind.Mica, "#336699"));
        plan.SetTheme.Should().BeNull();
        plan.SetBackdrop.Should().BeNull();
    }

    [Fact]
    public void SettingsChanged_BackdropDiffers_WritesFile_KeepingAccent()
    {
        var plan = ThemeSync.OnSettingsChanged(ThemeFileStatus.Ok, F(ZeroThemeMode.Dark, BackdropKind.Solid, "#336699"), G("Dark", "Acrylic"));
        plan.WriteFile.Should().Be(F(ZeroThemeMode.Dark, BackdropKind.Acrylic, "#336699"));
    }

    [Fact]
    public void SettingsChanged_NothingDiffers_DoesNotWrite()
    {
        ThemeSync.OnSettingsChanged(ThemeFileStatus.Ok, F(ZeroThemeMode.Dark, BackdropKind.Mica, "#336699"), G("Dark", "Mica"))
            .IsNoOp.Should().BeTrue();
    }

    [Fact]
    public void SettingsChanged_FileMissingOrCorrupt_ComparesAgainstDefaults()
    {
        foreach (var st in new[] { ThemeFileStatus.Missing, ThemeFileStatus.Invalid })
        {
            // El default del archivo es Transparente: un setting ajeno (mismos Tema y Fondo) no recrea el archivo.
            ThemeSync.OnSettingsChanged(st, ZeroTheme.Default, G(backdrop: "Transparent")).IsNoOp.Should().BeTrue();
            ThemeSync.OnSettingsChanged(st, ZeroTheme.Default, G("Light", "Transparent")).WriteFile.Should().Be(F(ZeroThemeMode.Light, BackdropKind.Transparent));
            ThemeSync.OnSettingsChanged(st, ZeroTheme.Default, G(backdrop: "Solid")).WriteFile.Should().Be(F(backdrop: BackdropKind.Solid));
        }
    }

    // --- Cambio desde el archivo ---

    [Fact]
    public void FileChanged_ModeAndBackdropDiffer_UpdatesSettings_NeverWritesFile()
    {
        var plan = ThemeSync.OnFileChanged(ThemeFileStatus.Ok, F(ZeroThemeMode.Light, BackdropKind.Mica, "#336699"), G("Dark", "Solid"));
        plan.SetTheme.Should().Be("Light");
        plan.SetBackdrop.Should().Be("Mica");
        plan.WriteFile.Should().BeNull();
        plan.Accent.Should().Be("#336699");
    }

    [Fact]
    public void FileChanged_OnlyAccentChanged_NoSettingsUpdate_ButAccentApplies()
    {
        var plan = ThemeSync.OnFileChanged(ThemeFileStatus.Ok, F(ZeroThemeMode.Dark, BackdropKind.Mica, "#AA0000"), G("Dark", "Mica"));
        plan.IsNoOp.Should().BeTrue();
        plan.Accent.Should().Be("#AA0000");
    }

    [Fact]
    public void FileChanged_AccentBackToSystem_IsReported()
    {
        ThemeSync.OnFileChanged(ThemeFileStatus.Ok, F(accent: "System"), G()).Accent.Should().Be("System");
    }

    [Theory]
    [InlineData(ThemeFileStatus.Missing)]
    [InlineData(ThemeFileStatus.Invalid)]
    public void FileChanged_DeletedOrCorrupt_TouchesNothing(ThemeFileStatus status)
    {
        var plan = ThemeSync.OnFileChanged(status, ZeroTheme.Default, G("Dark", "Mica"));
        plan.IsNoOp.Should().BeTrue();
        plan.Accent.Should().BeNull(); // se conserva el acento vigente
    }

    // --- Sin bucles ---

    [Fact]
    public void Echo_SettingsToFileToSettings_EndsInNoOp()
    {
        var general = G("Dark", "Mica");
        var file = F(ZeroThemeMode.Light, BackdropKind.Solid, "#336699");

        var write = ThemeSync.OnSettingsChanged(ThemeFileStatus.Ok, file, general).WriteFile!; // 1) escribe el archivo
        ThemeSync.OnFileChanged(ThemeFileStatus.Ok, write, general).IsNoOp.Should().BeTrue();  // 2) el watcher lee lo propio
        ThemeSync.OnSettingsChanged(ThemeFileStatus.Ok, write, general).IsNoOp.Should().BeTrue(); // 3) idempotente
    }

    [Fact]
    public void Echo_FileToSettingsToFile_EndsInNoOp()
    {
        var file = F(ZeroThemeMode.Light, BackdropKind.Acrylic, "#336699");
        var plan = ThemeSync.OnFileChanged(ThemeFileStatus.Ok, file, G("Dark", "Solid"));
        var applied = G(plan.SetTheme!, plan.SetBackdrop!);                                  // 1) settings adoptan el archivo
        ThemeSync.OnSettingsChanged(ThemeFileStatus.Ok, file, applied).IsNoOp.Should().BeTrue(); // 2) Changed: no escribe
        ThemeSync.OnFileChanged(ThemeFileStatus.Ok, file, applied).IsNoOp.Should().BeTrue();     // 3) repetir: nada
    }

    [Fact]
    public void FromSettings_NormalizesInvalidAccent()
    {
        ThemeSync.FromSettings(G("Dark"), "rojo").Accent.Should().Be("System");
        ThemeSync.FromSettings(G("Dark"), "#abcdef").Accent.Should().Be("#ABCDEF");
    }
}
