using FluentAssertions;
using ZeroStart.Core.Settings;
using ZeroStart.Core.Snippets;

namespace ZeroStart.Core.Tests.Snippets;

public sealed class SnippetCrudTests
{
    private static Snippet S(string kw, string name = "N", string text = "t") => new(name, kw, text);

    [Fact]
    public void Add_AppendsAndLeavesOriginalUntouched()
    {
        var s0 = new AppSettings();
        var r = SnippetCrud.Add(s0, S(";mail"));
        r.Ok.Should().BeTrue();
        r.Settings!.Snippets.Should().ContainSingle().Which.Keyword.Should().Be(";mail");
        s0.Snippets.Should().BeEmpty();
    }

    [Theory]
    [InlineData("", "La palabra clave no puede estar vacía.")]
    [InlineData("a b", "La palabra clave no puede tener espacios.")]
    [InlineData(";a\t", "La palabra clave no puede tener espacios.")]
    [InlineData("a", "La palabra clave debe tener al menos 2 caracteres.")]
    public void Add_InvalidKeyword_ReturnsSpanishError(string kw, string error)
    {
        var r = SnippetCrud.Add(new AppSettings(), S(kw));
        r.Ok.Should().BeFalse();
        r.Error.Should().Be(error);
        r.Settings.Should().BeNull();
    }

    [Fact]
    public void Add_TooLongKeyword_Fails() =>
        SnippetCrud.Add(new AppSettings(), S(new string('k', 33))).Ok.Should().BeFalse();

    [Fact]
    public void Add_EmptyNameOrText_Fails()
    {
        SnippetCrud.Add(new AppSettings(), S(";ok", name: " ")).Error.Should().Be("El nombre no puede estar vacío.");
        SnippetCrud.Add(new AppSettings(), S(";ok", text: "")).Error.Should().Be("El texto no puede estar vacío.");
    }

    [Fact]
    public void Add_DuplicateKeyword_FailsCaseSensitive()
    {
        var s = SnippetCrud.Add(new AppSettings(), S(";mail")).Settings!;
        SnippetCrud.Add(s, S(";mail")).Error.Should().Be("Ya existe un snippet con esa palabra clave.");
        SnippetCrud.Add(s, S(";MAIL")).Ok.Should().BeTrue();
    }

    [Fact]
    public void Update_ReplacesInPlace_AndAllowsKeepingSameKeyword()
    {
        var s = new AppSettings { Snippets = [S(";aa", "A"), S(";bb", "B")] };
        var r = SnippetCrud.Update(s, ";aa", S(";aa", "A2", "nuevo"));
        r.Ok.Should().BeTrue();
        r.Settings!.Snippets.Select(x => x.Name).Should().Equal("A2", "B");
    }

    [Fact]
    public void Update_ChangeKeyword_ToExistingOne_Fails()
    {
        var s = new AppSettings { Snippets = [S(";aa"), S(";bb")] };
        SnippetCrud.Update(s, ";aa", S(";bb")).Error.Should().Be("Ya existe un snippet con esa palabra clave.");
    }

    [Fact]
    public void Update_Unknown_Fails() =>
        SnippetCrud.Update(new AppSettings(), ";zz", S(";yy")).Error.Should().Be("No se encontró el snippet.");

    [Fact]
    public void Remove_RemovesByKeyword()
    {
        var s = new AppSettings { Snippets = [S(";aa"), S(";bb")] };
        SnippetCrud.Remove(s, ";aa").Settings!.Snippets.Select(x => x.Keyword).Should().Equal(";bb");
        SnippetCrud.Remove(s, ";zz").Ok.Should().BeFalse();
    }
}
