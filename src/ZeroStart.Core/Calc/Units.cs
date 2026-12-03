namespace ZeroStart.Core.Calc;

internal enum UnitCategory { Length, Mass, Temperature, Volume, Data, Time, Speed }

/// <summary>Unidad: valor_base = valor * Scale + Offset (el offset solo lo usa la temperatura, base = kelvin).</summary>
internal sealed record UnitDef(string Symbol, UnitCategory Category, double Scale, double Offset = 0)
{
    public double ToBase(double v) => v * Scale + Offset;
    public double FromBase(double b) => (b - Offset) / Scale;
}

/// <summary>
/// Tabla de unidades. Los nombres se buscan en minúsculas y sin diacríticos, así que "KM", "Km" y "kilómetros" son
/// válidos. Datos: kb/mb/gb/tb (y "b") son BYTES con base 1000; kib/mib/gib/tib son base 1024; los bits se escriben
/// bit/kbit/mbit/gbit/tbit. Como la búsqueda ignora mayúsculas, "Mb" y "MB" son lo mismo (bytes).
/// </summary>
internal static class Units
{
    private static readonly Dictionary<string, UnitDef> Map = Build();

    public static UnitDef? Lookup(string normalizedName) => Map.GetValueOrDefault(normalizedName);

    private static Dictionary<string, UnitDef> Build()
    {
        var m = new Dictionary<string, UnitDef>(StringComparer.Ordinal);
        void Add(UnitDef u, params string[] names) { foreach (var n in names) m[n] = u; }

        // Longitud (base: metro)
        Add(new("mm", UnitCategory.Length, 0.001), "mm", "milimetro", "milimetros", "millimeter", "millimeters", "millimetre", "millimetres");
        Add(new("cm", UnitCategory.Length, 0.01), "cm", "centimetro", "centimetros", "centimeter", "centimeters", "centimetre", "centimetres");
        Add(new("m", UnitCategory.Length, 1), "m", "metro", "metros", "meter", "meters", "metre", "metres");
        Add(new("km", UnitCategory.Length, 1000), "km", "kilometro", "kilometros", "kilometer", "kilometers", "kilometre", "kilometres");
        Add(new("in", UnitCategory.Length, 0.0254), "in", "inch", "inches", "pulgada", "pulgadas");
        Add(new("ft", UnitCategory.Length, 0.3048), "ft", "foot", "feet", "pie", "pies");
        Add(new("yd", UnitCategory.Length, 0.9144), "yd", "yard", "yards", "yarda", "yardas");
        Add(new("mi", UnitCategory.Length, 1609.344), "mi", "mile", "miles", "milla", "millas");

        // Masa (base: gramo)
        Add(new("mg", UnitCategory.Mass, 0.001), "mg", "miligramo", "miligramos", "milligram", "milligrams");
        Add(new("g", UnitCategory.Mass, 1), "g", "gramo", "gramos", "gram", "grams");
        Add(new("kg", UnitCategory.Mass, 1000), "kg", "kilo", "kilos", "kilogramo", "kilogramos", "kilogram", "kilograms");
        Add(new("t", UnitCategory.Mass, 1_000_000), "t", "tonelada", "toneladas", "ton", "tons", "tonne", "tonnes");
        Add(new("oz", UnitCategory.Mass, 28.349523125), "oz", "onza", "onzas", "ounce", "ounces");
        Add(new("lb", UnitCategory.Mass, 453.59237), "lb", "lbs", "libra", "libras", "pound", "pounds");

        // Temperatura (base: kelvin)
        Add(new("°C", UnitCategory.Temperature, 1, 273.15), "c", "celsius", "centigrado", "centigrados");
        Add(new("°F", UnitCategory.Temperature, 5.0 / 9.0, 273.15 - 32.0 * 5.0 / 9.0), "f", "fahrenheit");
        Add(new("K", UnitCategory.Temperature, 1), "k", "kelvin");

        // Volumen (base: litro; galón y onza fluida de EE.UU.)
        Add(new("ml", UnitCategory.Volume, 0.001), "ml", "mililitro", "mililitros", "milliliter", "milliliters", "millilitre", "millilitres");
        Add(new("l", UnitCategory.Volume, 1), "l", "lt", "litro", "litros", "liter", "liters", "litre", "litres");
        Add(new("gal", UnitCategory.Volume, 3.785411784), "gal", "galon", "galones", "gallon", "gallons");
        Add(new("fl oz", UnitCategory.Volume, 0.0295735295625), "floz");

        // Datos (base: byte). Decimal (1000) y binario (1024).
        Add(new("B", UnitCategory.Data, 1), "b", "byte", "bytes");
        Add(new("KB", UnitCategory.Data, 1e3), "kb", "kilobyte", "kilobytes");
        Add(new("MB", UnitCategory.Data, 1e6), "mb", "megabyte", "megabytes");
        Add(new("GB", UnitCategory.Data, 1e9), "gb", "gigabyte", "gigabytes");
        Add(new("TB", UnitCategory.Data, 1e12), "tb", "terabyte", "terabytes");
        Add(new("KiB", UnitCategory.Data, 1024.0), "kib");
        Add(new("MiB", UnitCategory.Data, 1024.0 * 1024), "mib");
        Add(new("GiB", UnitCategory.Data, 1024.0 * 1024 * 1024), "gib");
        Add(new("TiB", UnitCategory.Data, 1024.0 * 1024 * 1024 * 1024), "tib");
        Add(new("bit", UnitCategory.Data, 0.125), "bit", "bits");
        Add(new("kbit", UnitCategory.Data, 125.0), "kbit");
        Add(new("Mbit", UnitCategory.Data, 125e3), "mbit");
        Add(new("Gbit", UnitCategory.Data, 125e6), "gbit");
        Add(new("Tbit", UnitCategory.Data, 125e9), "tbit");

        // Tiempo (base: segundo)
        Add(new("ms", UnitCategory.Time, 0.001), "ms", "milisegundo", "milisegundos", "millisecond", "milliseconds");
        Add(new("s", UnitCategory.Time, 1), "s", "sec", "seg", "segundo", "segundos", "second", "seconds");
        Add(new("min", UnitCategory.Time, 60), "min", "mins", "minuto", "minutos", "minute", "minutes");
        Add(new("h", UnitCategory.Time, 3600), "h", "hr", "hs", "hora", "horas", "hour", "hours");
        Add(new("d", UnitCategory.Time, 86400), "d", "dia", "dias", "day", "days");
        Add(new("wk", UnitCategory.Time, 604800), "wk", "semana", "semanas", "week", "weeks");

        // Velocidad (base: m/s)
        Add(new("m/s", UnitCategory.Speed, 1), "m/s", "mps");
        Add(new("km/h", UnitCategory.Speed, 1000.0 / 3600.0), "km/h", "kmh", "kph", "kmph");
        Add(new("mph", UnitCategory.Speed, 0.44704), "mph");

        return m;
    }
}
