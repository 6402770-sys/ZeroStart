using System.Globalization;

namespace ZeroStart.Core.Search;

/// <summary>Normaliza el valor de un glifo: 4 dígitos hex ("E70B") se convierten al carácter; el resto queda igual.</summary>
public static class GlyphText
{
    public static string Resolve(string value)
    {
        if (value.Length == 4 && ushort.TryParse(value, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var cp))
            return ((char)cp).ToString();
        return value;
    }
}
