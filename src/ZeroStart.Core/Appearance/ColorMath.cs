namespace ZeroStart.Core.Appearance;

public readonly record struct Rgb(byte R, byte G, byte B)
{
    public static Rgb FromHex(string hex)
    {
        var s = hex.AsSpan().TrimStart('#');
        return new Rgb(Convert.ToByte(s[..2].ToString(), 16), Convert.ToByte(s.Slice(2, 2).ToString(), 16), Convert.ToByte(s.Slice(4, 2).ToString(), 16));
    }

    public string ToHex() => $"#{R:X2}{G:X2}{B:X2}";
}

/// <summary>Matemática de color pura (sin WPF): mezcla, aclarar/oscurecer y contraste WCAG.</summary>
public static class ColorMath
{
    /// <summary><paramref name="top"/> con opacidad <paramref name="alpha"/> sobre <paramref name="bottom"/>.</summary>
    public static Rgb Over(Rgb top, Rgb bottom, double alpha) => new(
        Mix(bottom.R, top.R, alpha), Mix(bottom.G, top.G, alpha), Mix(bottom.B, top.B, alpha));

    /// <summary>Aclara <paramref name="amount"/> (0..1) del camino hacia blanco.</summary>
    public static Rgb TowardWhite(Rgb c, double amount) => Over(new Rgb(255, 255, 255), c, amount);

    /// <summary>Oscurece <paramref name="amount"/> (0..1) del camino hacia negro.</summary>
    public static Rgb TowardBlack(Rgb c, double amount) => Over(new Rgb(0, 0, 0), c, amount);

    public static double Luminance(Rgb c) =>
        0.2126 * Linear(c.R) + 0.7152 * Linear(c.G) + 0.0722 * Linear(c.B);

    /// <summary>Relación de contraste WCAG (1..21).</summary>
    public static double Contrast(Rgb a, Rgb b)
    {
        double la = Luminance(a), lb = Luminance(b);
        if (la < lb) (la, lb) = (lb, la);
        return (la + 0.05) / (lb + 0.05);
    }

    private static byte Mix(byte under, byte over, double alpha) =>
        (byte)Math.Clamp((int)Math.Round(under + (over - under) * alpha), 0, 255);

    private static double Linear(byte v)
    {
        double s = v / 255.0;
        return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
    }
}
