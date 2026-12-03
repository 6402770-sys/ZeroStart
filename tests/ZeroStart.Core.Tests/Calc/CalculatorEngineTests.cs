using System.Globalization;
using FluentAssertions;
using ZeroStart.Core.Calc;

namespace ZeroStart.Core.Tests.Calc;

public class CalculatorEngineTests
{
    private static readonly CultureInfo EsAr = new("es-AR");
    private static readonly CultureInfo EnUs = new("en-US");

    /// <summary>Evalúa con el prefijo "=" (forced) en es-AR.</summary>
    private static string? Calc(string text) => CalculatorEngine.Evaluate(text, EsAr, forced: true)?.Value;

    /// <summary>Evalúa como búsqueda global (sin prefijo) en es-AR.</summary>
    private static string? Global(string text) => CalculatorEngine.Evaluate(text, EsAr, forced: false)?.Value;

    // ---- precedencia y asociatividad ----------------------------------------------------------------------

    [Theory]
    [InlineData("2+2*3", "8")]
    [InlineData("(2+3)*4", "20")]
    [InlineData("2^3^2", "512")]
    [InlineData("-2^2", "-4")]
    [InlineData("(-2)^2", "4")]
    [InlineData("2^-1", "0,5")]
    [InlineData("10-4-3", "3")]
    [InlineData("100/10/5", "2")]
    [InlineData("10/4", "2,5")]
    [InlineData("--3", "3")]
    [InlineData("+3", "3")]
    [InlineData("10 mod 3", "1")]
    [InlineData("10 % 3", "1")]
    [InlineData("2 × 3 ÷ 4", "1,5")]
    public void Precedence_and_associativity(string input, string expected) => Calc(input).Should().Be(expected);

    // ---- porcentaje ---------------------------------------------------------------------------------------

    [Theory]
    [InlineData("50%", "0,5")]
    [InlineData("200 + 10%", "220")]
    [InlineData("200 - 10%", "180")]
    [InlineData("200 * 10%", "20")]
    [InlineData("200 / 10%", "2000")]
    [InlineData("10% + 5", "5,1")]
    [InlineData("100 + 50% - 10%", "135")]
    public void Percent_semantics(string input, string expected) => Calc(input).Should().Be(expected);

    // ---- multiplicación implícita -------------------------------------------------------------------------

    [Theory]
    [InlineData("2pi", "6,283185307")]
    [InlineData("2 pi", "6,283185307")]
    [InlineData("3(4+1)", "15")]
    [InlineData("2(3)(4)", "24")]
    [InlineData("2tau", "12,56637061")]
    [InlineData("2e", "5,436563657")]
    public void Implicit_multiplication(string input, string expected) => Calc(input).Should().Be(expected);

    // ---- funciones y constantes ---------------------------------------------------------------------------

    [Theory]
    [InlineData("sqrt(16)", "4")]
    [InlineData("cbrt(27)", "3")]
    [InlineData("abs(-5)", "5")]
    [InlineData("round(2.5)", "3")]
    [InlineData("round(-2.5)", "-3")]
    [InlineData("floor(2,7)", "2")]
    [InlineData("ceil(2.1)", "3")]
    [InlineData("ln(e)", "1")]
    [InlineData("log(1000)", "3")]
    [InlineData("log2(8)", "3")]
    [InlineData("exp(0)", "1")]
    [InlineData("sin(0)", "0")]
    [InlineData("sin(pi)", "0")]
    [InlineData("cos(0)", "1")]
    [InlineData("tan(0)", "0")]
    [InlineData("asin(1)", "1,570796327")]
    [InlineData("acos(1)", "0")]
    [InlineData("atan(1)", "0,7853981634")]
    [InlineData("min(3,1,2)", "1")]
    [InlineData("max(1, 5, 3)", "5")]
    [InlineData("max(1.5, 2.5)", "2,5")]
    [InlineData("min(4, 2) + max(1, 2)", "4")]
    [InlineData("sqrt(2)^2", "2")]
    public void Functions(string input, string expected) => Calc(input).Should().Be(expected);

    [Theory]
    [InlineData("pi", "3,141592654")]
    [InlineData("π*2", "6,283185307")]
    [InlineData("tau", "6,283185307")]
    [InlineData("e^2", "7,389056099")]
    public void Constants(string input, string expected) => Calc(input).Should().Be(expected);

    [Theory]
    [InlineData("5!", "120")]
    [InlineData("0!", "1")]
    [InlineData("10!", "3.628.800")]
    [InlineData("3!!", "720")]
    [InlineData("2^3!", "64")]
    public void Factorial_ok(string input, string expected) => Calc(input).Should().Be(expected);

    [Theory]
    [InlineData("171!")]
    [InlineData("2.5!")]
    [InlineData("(-1)!")]
    public void Factorial_rejected(string input) => Calc(input).Should().BeNull();

    // ---- separador decimal --------------------------------------------------------------------------------

    [Theory]
    [InlineData("2,5 * 2", "5")]
    [InlineData("2.5*2", "5")]
    [InlineData("1,5+1,5", "3")]
    [InlineData("0,1+0,2", "0,3")]
    [InlineData(".5+.5", "1")]
    [InlineData(",5+,5", "1")]
    [InlineData("1,5e3", "1500")]
    [InlineData("sqrt(1,44)", "1,2")]
    [InlineData("1e3", "1000")]
    public void Decimal_separators(string input, string expected) => Calc(input).Should().Be(expected);

    [Fact]
    public void Comma_inside_variadic_call_is_an_argument_separator()
    {
        Calc("max(2,5)").Should().Be("5");
        Calc("max(2.5,1.5)*2").Should().Be("5");
    }

    [Fact]
    public void En_us_formats_with_dot_and_still_reads_comma_as_decimal()
    {
        CalculatorEngine.Evaluate("12345.67", EnUs, true)!.Value.Should().Be("12,345.67");
        CalculatorEngine.Evaluate("2,5 * 2", EnUs, true)!.Value.Should().Be("5");
    }

    // ---- formato ------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("12345.67", "12.345,67")]
    [InlineData("-12345.6789", "-12.345,6789")]
    [InlineData("1000000", "1.000.000")]
    [InlineData("10000", "10.000")]
    [InlineData("9999", "9999")]
    [InlineData("9999.99999999999", "10.000")]
    [InlineData("1/3", "0,3333333333")]
    [InlineData("2/3", "0,6666666667")]
    [InlineData("0.1+0.2", "0,3")]
    [InlineData("1.50", "1,5")]
    [InlineData("100", "100")]
    [InlineData("0.0001", "0,0001")]
    [InlineData("1/1000000000", "1e-9")]
    [InlineData("1e21", "1e21")]
    [InlineData("123456789.123456", "123.456.789,1")]
    public void Formatting(string input, string expected) => Calc(input).Should().Be(expected);

    // ---- unidades -----------------------------------------------------------------------------------------

    [Theory]
    [InlineData("10 km to mi", "6,213711922 mi")]
    [InlineData("1 mi to km", "1,609344 km")]
    [InlineData("12 in to cm", "30,48 cm")]
    [InlineData("10 in to cm", "25,4 cm")]
    [InlineData("5 km in mi", "3,106855961 mi")]
    [InlineData("1 ft in in", "12 in")]
    [InlineData("1 yd to ft", "3 ft")]
    [InlineData("5 mm to cm", "0,5 cm")]
    [InlineData("5 kg en lb", "11,02311311 lb")]
    [InlineData("1 lb to oz", "16 oz")]
    [InlineData("1 t to kg", "1000 kg")]
    [InlineData("500 mg to g", "0,5 g")]
    [InlineData("1 l to ml", "1000 ml")]
    [InlineData("1 gal to l", "3,785411784 l")]
    [InlineData("1 floz to ml", "29,57352956 ml")]
    [InlineData("1 gb a mb", "1000 MB")]
    [InlineData("1 gib to mib", "1024 MiB")]
    [InlineData("1 kib to b", "1024 B")]
    [InlineData("1 tb to gb", "1000 GB")]
    [InlineData("8 bit to b", "1 B")]
    [InlineData("1 gib to mb", "1073,741824 MB")]
    [InlineData("90 min to h", "1,5 h")]
    [InlineData("1 d to h", "24 h")]
    [InlineData("1 wk to d", "7 d")]
    [InlineData("500 ms to s", "0,5 s")]
    [InlineData("100 km/h to mph", "62,13711922 mph")]
    [InlineData("10 m/s to km/h", "36 km/h")]
    [InlineData("60 mph to kmh", "96,56064 km/h")]
    public void Units_conversion(string input, string expected) => Calc(input).Should().Be(expected);

    [Theory]
    [InlineData("100 f to c", "37,77777778 °C")]
    [InlineData("0 c to f", "32 °F")]
    [InlineData("100 c to f", "212 °F")]
    [InlineData("100 c to k", "373,15 K")]
    [InlineData("0 k to c", "-273,15 °C")]
    [InlineData("100°F to °C", "37,77777778 °C")]
    [InlineData("-40 c to f", "-40 °F")]
    [InlineData("100 grados f a c", "37,77777778 °C")]
    [InlineData("25 celsius a fahrenheit", "77 °F")]
    public void Temperature_offsets(string input, string expected) => Calc(input).Should().Be(expected);

    [Theory]
    [InlineData("10 kilómetros a millas", "6,213711922 mi")]
    [InlineData("5 kilos a libras", "11,02311311 lb")]
    [InlineData("2 horas en minutos", "120 min")]
    [InlineData("3 días a horas", "72 h")]
    [InlineData("1 litro a ml", "1000 ml")]
    [InlineData("100 metros a pies", "328,0839895 ft")]
    [InlineData("30 segundos a minutos", "0,5 min")]
    public void Spanish_unit_names(string input, string expected) => Calc(input).Should().Be(expected);

    [Theory]
    [InlineData("5 km + 300 m to m", "5300 m")]
    [InlineData("5 km + 300 m", "5,3 km")]
    [InlineData("2 * 5 km", "10 km")]
    [InlineData("10 km / 2", "5 km")]
    [InlineData("10 km / 5 m", "2000")]
    [InlineData("2 h + 30 min to min", "150 min")]
    [InlineData("10 km", "10 km")]
    public void Unit_arithmetic(string input, string expected) => Calc(input).Should().Be(expected);

    [Theory]
    [InlineData("10 km to kg")]
    [InlineData("10 to km")]
    [InlineData("10 km + 5")]
    [InlineData("10 km * 5 km")]
    [InlineData("10 c + 5 c")]
    [InlineData("10 km to hex")]
    [InlineData("10 in cm")]
    public void Units_incompatible(string input) => Calc(input).Should().BeNull();

    // ---- bases --------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("255 to hex", "0xFF")]
    [InlineData("255 to bin", "0b11111111")]
    [InlineData("255 to oct", "0o377")]
    [InlineData("255 en hexadecimal", "0xFF")]
    [InlineData("0x1F to dec", "31")]
    [InlineData("0b1010 to hex", "0xA")]
    [InlineData("0o17 to dec", "15")]
    [InlineData("0xFF to bin", "0b11111111")]
    [InlineData("0xFF + 1", "256")]
    [InlineData("0x1F", "31")]
    [InlineData("0b101", "5")]
    [InlineData("-255 to hex", "-0xFF")]
    [InlineData("0xFF + 0b1 to hex", "0x100")]
    public void Bases(string input, string expected) => Calc(input).Should().Be(expected);

    [Theory]
    [InlineData("1.5 to hex")]
    [InlineData("0xFFFFFFFFFFFFFFFFF")]
    public void Bases_rejected(string input) => Calc(input).Should().BeNull();

    // ---- errores y límites (con prefijo) ------------------------------------------------------------------

    [Theory]
    [InlineData("1/0")]
    [InlineData("0/0")]
    [InlineData("sqrt(-1)")]
    [InlineData("ln(0)")]
    [InlineData("(-8)^(1/3)")]
    [InlineData("2^10000")]
    [InlineData("5 mod 0")]
    [InlineData("1 +")]
    [InlineData("((")]
    [InlineData("sqrt(")]
    [InlineData("sqrt(max(1,2),3)")]
    [InlineData("hello")]
    [InlineData("2 $ 3")]
    [InlineData("1.2.3")]
    [InlineData("")]
    [InlineData("   ")]
    public void Errors_produce_no_result_even_with_prefix(string input) => Calc(input).Should().BeNull();

    [Fact]
    public void Input_longer_than_256_chars_is_rejected()
    {
        string ok = string.Join("+", Enumerable.Repeat("1", 128)); // 255 chars
        ok.Length.Should().BeLessThanOrEqualTo(256);
        Calc(ok).Should().Be("128");
        Calc(ok + "+1+1").Should().BeNull();
        Calc(new string('1', 300)).Should().BeNull();
    }

    [Fact]
    public void Deep_nesting_is_rejected_without_overflow()
    {
        string deep = new string('(', 100) + "1" + new string(')', 100);
        Calc(deep).Should().BeNull();
        Calc(new string('-', 200) + "1").Should().BeNull();
        Calc("((((1+2))))").Should().Be("3");
    }

    // ---- búsqueda global: positivos -----------------------------------------------------------------------

    [Theory]
    [InlineData("2+2", "4")]
    [InlineData("2 + 2 × 3", "8")]
    [InlineData("sqrt(16)", "4")]
    [InlineData("100 / 4", "25")]
    [InlineData("10 km to mi", "6,213711922 mi")]
    [InlineData("255 to hex", "0xFF")]
    [InlineData("0xFF + 1", "256")]
    [InlineData("200 + 10%", "220")]
    [InlineData("3(4+1)", "15")]
    [InlineData("pi * 2", "6,283185307")]
    [InlineData("5!", "120")]
    [InlineData("10-5", "5")]
    [InlineData("40/5", "8")]
    [InlineData("max(1,2)+1", "3")]
    public void Global_math_is_recognised(string input, string expected) => Global(input).Should().Be(expected);

    // ---- búsqueda global: negativos -----------------------------------------------------------------------

    [Theory]
    [InlineData("windows 11")]
    [InlineData("7zip")]
    [InlineData("7-zip")]
    [InlineData("2048")]
    [InlineData("2048 game")]
    [InlineData("12/03")]
    [InlineData("12/03/2024")]
    [InlineData("12-03")]
    [InlineData("2024-12-03")]
    [InlineData("555-1234")]
    [InlineData("hello")]
    [InlineData("c++")]
    [InlineData("")]
    [InlineData("1 +")]
    [InlineData("((")]
    [InlineData("sqrt(")]
    [InlineData("10 km to kg")]
    [InlineData("-5")]
    [InlineData("(5)")]
    [InlineData("3,14")]
    [InlineData("pi")]
    [InlineData("e")]
    [InlineData("50%")]
    [InlineData("10 km")]
    [InlineData("4k")]
    [InlineData("1password")]
    [InlineData("office 365")]
    [InlineData("192.168.1.1")]
    [InlineData("1/0")]
    public void Global_non_math_produces_no_result(string input) => Global(input).Should().BeNull();

    [Fact]
    public void Global_rejects_300_char_input()
    {
        Global(string.Join("+", Enumerable.Repeat("1", 150))).Should().BeNull();
        Global(new string('1', 300)).Should().BeNull();
    }

    [Fact]
    public void Date_like_input_still_evaluates_with_prefix()
    {
        Calc("12/03").Should().Be("4");
        Calc("12-03").Should().Be("9");
    }

    // ---- expresión normalizada ----------------------------------------------------------------------------

    [Theory]
    [InlineData("2+2*3", "2 + 2 × 3 =")]
    [InlineData("10 km to mi", "10 km to mi =")]
    [InlineData("10km/h to mph", "10 km/h to mph =")]
    [InlineData("sqrt(16)+1", "sqrt(16) + 1 =")]
    [InlineData("-3 + 2", "-3 + 2 =")]
    [InlineData("10 / 4", "10 ÷ 4 =")]
    [InlineData("2^3", "2^3 =")]
    [InlineData("50%", "50% =")]
    [InlineData("max(1,2)", "max(1, 2) =")]
    [InlineData("100°F to °C", "100°f to °c =")]
    public void Normalized_expression(string input, string expected) =>
        CalculatorEngine.Evaluate(input, EsAr, true)!.Expression.Should().Be(expected);

    [Fact]
    public void Typical_evaluation_is_fast()
    {
        CalculatorEngine.Evaluate("2+2*3", EsAr, false); // calentar
        var sw = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 0; i < 1000; i++) CalculatorEngine.Evaluate("2+2*3-4/5", EsAr, false);
        sw.Stop();
        sw.Elapsed.TotalMilliseconds.Should().BeLessThan(1000); // < 1 ms por evaluación, con mucho margen
    }
}
