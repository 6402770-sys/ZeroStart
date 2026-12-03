using FluentAssertions;
using ZeroStart.Core.Apps;

namespace ZeroStart.Core.Tests.Apps;

public class CategoryResolverTests
{
    private static readonly CategoryResolver R = CategoryResolver.Default;

    private static string Resolve(string name, string? exe = null, string? aumid = null, string? folder = null,
        IReadOnlyDictionary<string, string>? overrides = null, string id = "app:x") =>
        R.Resolve(new AppDescriptor(id, name, exe, aumid, folder), overrides);

    [Fact]
    public void User_override_wins_over_everything()
    {
        var o = new Dictionary<string, string> { ["app:code"] = "Juegos" };
        Resolve("Visual Studio Code", @"C:\x\Code.exe", id: "app:code", overrides: o).Should().Be("Juegos");
    }

    [Fact]
    public void Blank_override_is_ignored()
    {
        var o = new Dictionary<string, string> { ["app:x"] = "  " };
        Resolve("Steam", overrides: o).Should().Be("Juegos");
    }

    [Theory]
    [InlineData("Windows Tools")]
    [InlineData("Herramientas de Windows")]
    [InlineData("Administrative Tools")]
    [InlineData("System Tools")]
    [InlineData("Accessibility")]
    [InlineData("Accesibilidad")]
    public void System_folders_map_to_Sistema(string folder) =>
        Resolve("Algo desconocido", folder: folder).Should().Be("Sistema");

    [Fact]
    public void Accessories_is_a_soft_fallback_to_Productividad() =>
        Resolve("Algo desconocido", folder: "Accessories").Should().Be("Productividad");

    [Fact]
    public void Exact_exe_rule_beats_the_Accessories_folder() =>
        Resolve("Paint", exe: @"C:\Windows\System32\mspaint.exe", folder: "Accessories").Should().Be("Creatividad");

    [Fact]
    public void Startup_folder_is_skipped()
    {
        CategoryResolver.ShouldSkip("Startup").Should().BeTrue();
        CategoryResolver.ShouldSkip("Inicio").Should().BeTrue();
        CategoryResolver.ShouldSkip("Steam").Should().BeFalse();
        CategoryResolver.ShouldSkip(null).Should().BeFalse();
    }

    [Theory]
    [InlineData("Visual Studio Code", @"C:\Users\u\AppData\Local\Programs\Microsoft VS Code\Code.exe", null, "Desarrollo")]
    [InlineData("Terminal", null, "Microsoft.WindowsTerminal_8wekyb3d8bbwe!App", "Desarrollo")]
    [InlineData("Steam", @"C:\Program Files (x86)\Steam\steam.exe", null, "Juegos")]
    [InlineData("Google Chrome", @"C:\Program Files\Google\Chrome\Application\CHROME.EXE", null, "Internet")]
    [InlineData("Spotify", null, "SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify", "Multimedia")]
    [InlineData("Calculadora", null, "Microsoft.WindowsCalculator_8wekyb3d8bbwe!App", "Productividad")]
    [InlineData("Configuración", null, "windows.immersivecontrolpanel_cw5n1h2txyewy!microsoft.windows.immersivecontrolpanel", "Sistema")]
    [InlineData("Administrador de tareas", @"C:\Windows\system32\taskmgr.exe", null, "Sistema")]
    [InlineData("Adobe Photoshop 2025", null, null, "Creatividad")]
    public void Table_rules_match(string name, string? exe, string? aumid, string expected) =>
        Resolve(name, exe, aumid).Should().Be(expected);

    [Theory]
    [InlineData("BLOC DE NOTAS", "Productividad")]
    [InlineData("Símbolo del sistema", "Desarrollo")]
    [InlineData("simbolo del sistema", "Desarrollo")]
    [InlineData("Configuracion", "Sistema")]
    [InlineData("MICROSOFT EDGE", "Internet")]
    public void Name_rules_ignore_case_and_accents(string name, string expected) =>
        Resolve(name).Should().Be(expected);

    [Fact]
    public void Keywords_match_whole_words_only()
    {
        // "word" no debe matchear dentro de "Password Manager".
        Resolve("Password Manager Pro").Should().Be("Otros");
        Resolve("Microsoft Word").Should().Be("Productividad");
    }

    [Fact]
    public void Longest_keyword_wins() =>
        Resolve("Windows Terminal Preview").Should().Be("Desarrollo");

    [Fact]
    public void Unknown_app_falls_back_to_Otros() =>
        Resolve("Zzyzx Frobnicator 9000").Should().Be("Otros");

    [Fact]
    public void Custom_json_is_supported()
    {
        var r = CategoryResolver.FromJson("""{"rules":[{"category":"Mía","exe":["foo.exe"],"name":["bar baz"]}]}""");
        r.Resolve(new AppDescriptor("a", "x", @"D:\FOO.EXE")).Should().Be("Mía");
        r.Resolve(new AppDescriptor("a", "El Bar Baz")).Should().Be("Mía");
        r.Resolve(new AppDescriptor("a", "otra")).Should().Be("Otros");
    }

    [Fact]
    public void Embedded_table_has_enough_rules_and_known_categories()
    {
        var known = Categories.Default.Select(c => c.Name).ToHashSet();
        foreach (var name in new[] { "Postman", "Discord", "OBS Studio", "Notepad++", "Figma", "WinRAR", "Blender" })
            known.Should().Contain(Resolve(name));
    }
}
