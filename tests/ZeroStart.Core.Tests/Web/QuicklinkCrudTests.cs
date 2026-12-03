using FluentAssertions;
using ZeroStart.Core.Settings;
using ZeroStart.Core.Web;

namespace ZeroStart.Core.Tests.Web;

public sealed class QuicklinkCrudTests
{
    private static Quicklink Q(string kw = "gh", string url = "https://github.com/search?q={query}", string name = "GitHub") => new(name, kw, url);

    [Fact]
    public void Add_AppendsAndLeavesOriginalUntouched()
    {
        var s0 = new AppSettings();
        var r = QuicklinkCrud.Add(s0, Q());
        r.Ok.Should().BeTrue();
        r.Settings!.Quicklinks.Should().ContainSingle().Which.Keyword.Should().Be("gh");
        s0.Quicklinks.Should().BeEmpty();
    }

    [Theory]
    [InlineData("", "https://x.com/?q={query}", "N", "La palabra clave no puede estar vacía.")]
    [InlineData("a b", "https://x.com/?q={query}", "N", "La palabra clave no puede tener espacios.")]
    [InlineData("kw", "https://x.com/?q={query}", " ", "El nombre no puede estar vacío.")]
    [InlineData("kw", "", "N", "La URL no puede estar vacía.")]
    [InlineData("kw", "ftp://x.com/{query}", "N", "La URL debe empezar con http:// o https://.")]
    [InlineData("kw", "x.com/{query}", "N", "La URL debe empezar con http:// o https://.")]
    [InlineData("kw", "https://x.com/", "N", "La URL debe incluir {query} donde va la búsqueda.")]
    public void Add_Invalid_ReturnsSpanishError(string kw, string url, string name, string error)
    {
        var r = QuicklinkCrud.Add(new AppSettings(), Q(kw, url, name));
        r.Ok.Should().BeFalse();
        r.Error.Should().Be(error);
    }

    [Fact]
    public void Add_DuplicateKeyword_IgnoringCase_Fails()
    {
        var s = QuicklinkCrud.Add(new AppSettings(), Q("gh")).Settings!;
        QuicklinkCrud.Add(s, Q("GH")).Error.Should().Be("Ya existe un quicklink con esa palabra clave.");
    }

    [Fact]
    public void Update_KeepsPositionAndAllowsSameKeyword()
    {
        var s = QuicklinkCrud.Add(QuicklinkCrud.Add(new AppSettings(), Q("a")).Settings!, Q("b")).Settings!;
        var r = QuicklinkCrud.Update(s, "a", Q("a", "https://y.com/?q={query}", "Nuevo"));
        r.Ok.Should().BeTrue();
        r.Settings!.Quicklinks[0].Name.Should().Be("Nuevo");
        r.Settings.Quicklinks[1].Keyword.Should().Be("b");
        QuicklinkCrud.Update(s, "a", Q("b")).Ok.Should().BeFalse();
        QuicklinkCrud.Update(s, "zz", Q("zz")).Error.Should().Be("No se encontró el quicklink.");
    }

    [Fact]
    public void Remove_RemovesOrFails()
    {
        var s = QuicklinkCrud.Add(new AppSettings(), Q("a")).Settings!;
        QuicklinkCrud.Remove(s, "a").Settings!.Quicklinks.Should().BeEmpty();
        QuicklinkCrud.Remove(s, "x").Ok.Should().BeFalse();
    }
}
