using System.Globalization;
using FluentAssertions;
using ZeroStart.Core.Localization;

namespace ZeroStart.Core.Tests.Localization;

/// <summary>
/// Tests que cambian el idioma global: van en una colección sin paralelismo (xUnit la corre sola, después de las demás)
/// y siempre vuelven a español, que es lo que esperan el resto de los tests.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class EnglishCollection
{
    public const string Name = "Idioma global";
}

public sealed class LResolveTests
{
    [Theory]
    [InlineData("es", "en-US", Lang.Es)]
    [InlineData("en", "es-AR", Lang.En)]
    [InlineData("System", "es-ES", Lang.Es)]
    [InlineData("System", "es-419", Lang.Es)]
    [InlineData("System", "en-GB", Lang.En)]
    [InlineData("System", "pt-BR", Lang.En)]
    [InlineData(null, "es-MX", Lang.Es)]
    [InlineData("xx", "fr-FR", Lang.En)]
    public void Resolve(string? setting, string windows, Lang expected) =>
        L.Resolve(setting, CultureInfo.GetCultureInfo(windows)).Should().Be(expected);
}

[Collection(EnglishCollection.Name)]
public sealed class LSwitchTests
{
    [Fact]
    public void T_PicksTheCurrentLanguage_AndCultureFollows()
    {
        try
        {
            L.Set(Lang.En);
            L.T("Abrir", "Open").Should().Be("Open");
            L.Culture.Name.Should().Be("en-US");
        }
        finally { L.Set(Lang.Es); }
        L.T("Abrir", "Open").Should().Be("Abrir");
        L.Culture.Name.Should().Be("es-AR");
    }
}
