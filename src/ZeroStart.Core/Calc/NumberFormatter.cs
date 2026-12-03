using System.Globalization;
using System.Text;

namespace ZeroStart.Core.Calc;

/// <summary>Formato de resultados: cultura dada, máx. 10 cifras significativas, sin ceros finales, agrupación ≥ 10000.</summary>
internal static class NumberFormatter
{
    private const int Significant = 10;

    public static string Format(double x, CultureInfo culture)
    {
        if (x == 0 || !double.IsFinite(x)) return "0";
        var nf = culture.NumberFormat;

        string e = Math.Abs(x).ToString("E9", CultureInfo.InvariantCulture); // d.dddddddddE+ddd
        int ei = e.IndexOf('E');
        int exp = int.Parse(e.AsSpan(ei + 1), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
        string digits = (e[0].ToString() + e.Substring(2, Significant - 1)).TrimEnd('0');
        if (digits.Length == 0) digits = "0";
        string sign = x < 0 ? nf.NegativeSign : "";

        if (exp >= 21 || exp < -7)
        {
            string mant = digits.Length > 1 ? digits[..1] + nf.NumberDecimalSeparator + digits[1..] : digits;
            return sign + mant + "e" + exp.ToString(CultureInfo.InvariantCulture);
        }

        string intPart, frac;
        if (exp >= 0)
        {
            int intLen = exp + 1;
            intPart = digits.Length >= intLen ? digits[..intLen] : digits + new string('0', intLen - digits.Length);
            frac = digits.Length > intLen ? digits[intLen..] : "";
        }
        else
        {
            intPart = "0";
            frac = new string('0', -exp - 1) + digits;
        }

        if (intPart.Length >= 5) intPart = Group(intPart, nf);
        return frac.Length == 0 ? sign + intPart : sign + intPart + nf.NumberDecimalSeparator + frac;
    }

    private static string Group(string digits, NumberFormatInfo nf)
    {
        int[] sizes = nf.NumberGroupSizes;
        if (sizes.Length == 0 || sizes[0] == 0) return digits;
        var parts = new List<string>(8);
        int pos = digits.Length, si = 0;
        while (pos > 0)
        {
            int size = sizes[si];
            if (size <= 0 || size >= pos) { parts.Add(digits[..pos]); break; }
            parts.Add(digits.Substring(pos - size, size));
            pos -= size;
            if (si < sizes.Length - 1) si++;
        }
        parts.Reverse();
        var sb = new StringBuilder(digits.Length + parts.Count * 2);
        for (int i = 0; i < parts.Count; i++)
        {
            if (i > 0) sb.Append(nf.NumberGroupSeparator);
            sb.Append(parts[i]);
        }
        return sb.ToString();
    }
}
