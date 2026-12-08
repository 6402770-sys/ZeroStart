using System.Text;
using FluentAssertions;
using ZeroStart.Core.Appearance;

namespace ZeroStart.Core.Tests.Appearance;

public sealed class ZeroThemeTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "zs-theme-" + Guid.NewGuid().ToString("N"));
    private string FilePath => Path.Combine(_dir, "Zero", "theme.json");

    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    private void WriteRaw(string text, bool bom = false)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllBytes(FilePath, [.. (bom ? new byte[] { 0xEF, 0xBB, 0xBF } : []), .. Encoding.UTF8.GetBytes(text)]);
    }

    [Fact]
    public void Missing_ReportsMissing_AndLoadGivesDefaults()
    {
        ZeroTheme.TryRead(FilePath, out var t).Should().Be(ThemeFileStatus.Missing);
        t.Should().Be(ZeroTheme.Default);
        ZeroTheme.Load(FilePath).Should().Be(ZeroTheme.Default);
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("")]
    [InlineData("[1,2]")]
    [InlineData("\"hola\"")]
    public void Corrupt_ReportsInvalid_AndLeavesFileUntouched(string content)
    {
        WriteRaw(content);
        ZeroTheme.TryRead(FilePath, out var t).Should().Be(ThemeFileStatus.Invalid);
        t.Should().Be(ZeroTheme.Default);
        File.ReadAllText(FilePath).Should().Be(content);
        Directory.GetFiles(Path.GetDirectoryName(FilePath)!).Should().ContainSingle();
    }

    [Fact]
    public void Reads_ReferenceFormat_CaseInsensitive_WithBom()
    {
        WriteRaw("""{ "version": 1, "mode": "Dark", "accent": "#0a84ff", "backdrop": "Mica" }""", bom: true);
        ZeroTheme.TryRead(FilePath, out var t).Should().Be(ThemeFileStatus.Ok);
        t.Mode.Should().Be(ZeroThemeMode.Dark);
        t.Accent.Should().Be("#0A84FF");
        t.Backdrop.Should().Be(BackdropKind.Mica);
    }

    [Fact]
    public void Default_IsTransparent_AndReadsTransparentCaseInsensitive()
    {
        ZeroTheme.Default.Backdrop.Should().Be(BackdropKind.Transparent);
        WriteRaw("""{ "version": 1, "backdrop": "transparent" }""");
        ZeroTheme.TryRead(FilePath, out var t).Should().Be(ThemeFileStatus.Ok);
        t.Backdrop.Should().Be(BackdropKind.Transparent);
        WriteRaw("""{ "version": 1, "mode": "Dark" }""");
        ZeroTheme.TryRead(FilePath, out var noField).Should().Be(ThemeFileStatus.Ok);
        noField.Backdrop.Should().Be(BackdropKind.Transparent); // sin el campo: default de fábrica
        WriteRaw("""{ "version": 1, "backdrop": "Cristal" }""");
        ZeroTheme.TryRead(FilePath, out var weird).Should().Be(ThemeFileStatus.Ok);
        weird.Backdrop.Should().Be(BackdropKind.Solid); // desconocido: Sólido
    }

    [Fact]
    public void Transparent_RoundTrip_WritesExactText()
    {
        new ZeroTheme { Backdrop = BackdropKind.Transparent }.Save(FilePath);
        File.ReadAllText(FilePath).Should().Contain("\"backdrop\": \"Transparent\"");
        ZeroTheme.Load(FilePath).Backdrop.Should().Be(BackdropKind.Transparent);
    }

    [Fact]
    public void UnknownOrMissingFields_FallBackFieldByField()
    {
        WriteRaw("""{ "mode": "Purple", "accent": "azul", "backdrop": "Acrylic" }""");
        ZeroTheme.TryRead(FilePath, out var t).Should().Be(ThemeFileStatus.Ok);
        t.Mode.Should().Be(ZeroThemeMode.System);
        t.Accent.Should().Be("System");
        t.Backdrop.Should().Be(BackdropKind.Acrylic);
    }

    [Fact]
    public void Save_WritesSharedJsonFormat_AndRoundTrips()
    {
        new ZeroTheme { Mode = ZeroThemeMode.Light, Accent = "#112233", Backdrop = BackdropKind.Acrylic }.Save(FilePath);
        using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(FilePath));
        var root = doc.RootElement;
        root.GetProperty("version").GetInt32().Should().Be(1);
        root.GetProperty("mode").GetString().Should().Be("Light");
        root.GetProperty("accent").GetString().Should().Be("#112233");
        root.GetProperty("backdrop").GetString().Should().Be("Acrylic");
        Directory.GetFiles(Path.GetDirectoryName(FilePath)!).Should().ContainSingle(); // sin .tmp
        ZeroTheme.Load(FilePath).Should().Be(new ZeroTheme { Mode = ZeroThemeMode.Light, Accent = "#112233", Backdrop = BackdropKind.Acrylic });
    }

    [Fact]
    public void Save_InvalidAccent_WritesSystem_AndKeepsUnknownProperties()
    {
        WriteRaw("""{ "version": 1, "mode": "Dark", "accent": "#FFFFFF", "backdrop": "Solid", "extra": { "x": 1 } }""");
        (ZeroTheme.Load(FilePath) with { Accent = "rojo", Mode = ZeroThemeMode.Light }).Save(FilePath);
        using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(FilePath));
        doc.RootElement.GetProperty("accent").GetString().Should().Be("System");
        doc.RootElement.GetProperty("mode").GetString().Should().Be("Light");
        doc.RootElement.GetProperty("extra").GetProperty("x").GetInt32().Should().Be(1);
    }

    [Theory]
    [InlineData("#00ff7f", true, "#00FF7F")]
    [InlineData("  #ABCDEF ", true, "#ABCDEF")]
    [InlineData("System", false, "")]
    [InlineData("#FFF", false, "")]
    [InlineData("#GGGGGG", false, "")]
    [InlineData("123456", false, "")]
    [InlineData(null, false, "")]
    public void TryNormalizeHexColor(string? input, bool ok, string expected)
    {
        ZeroTheme.TryNormalizeHexColor(input, out var hex).Should().Be(ok);
        hex.Should().Be(expected);
    }

    [Fact]
    public void TryGetAccentRgb_OnlyForHex()
    {
        new ZeroTheme { Accent = "#102030" }.TryGetAccentRgb(out var rgb).Should().BeTrue();
        rgb.Should().Be(new Rgb(0x10, 0x20, 0x30));
        new ZeroTheme().TryGetAccentRgb(out _).Should().BeFalse();
    }
}
