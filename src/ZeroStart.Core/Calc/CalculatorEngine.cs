using System.Globalization;
using System.Text;

namespace ZeroStart.Core.Calc;

/// <summary>Resultado de una evaluación: texto formateado y expresión normalizada ("2 + 2 × 3 =").</summary>
public sealed record CalcResult(string Value, string Expression);

/// <summary>
/// Fachada de la calculadora: tokeniza, evalúa y formatea. Nunca lanza: cualquier error devuelve null.
/// Separador decimal: si el texto tiene ',' y no hay una llamada a min/max (los únicos con varios argumentos),
/// la coma es decimal; el punto siempre es decimal. Los separadores de miles no se soportan.
/// </summary>
public static class CalculatorEngine
{
    public const int MaxLength = 256;

    /// <param name="text">Expresión sin prefijo.</param>
    /// <param name="culture">Cultura del formato de salida (p. ej. CultureInfo.CurrentCulture).</param>
    /// <param name="forced">
    /// true = el usuario usó el prefijo "=": se acepta cualquier expresión que parsee (incluso un número solo).
    /// false = búsqueda global: solo si es claramente matemática (ver <see cref="LooksLikeNonMath"/> y la regla de operador).
    /// </param>
    public static CalcResult? Evaluate(string? text, CultureInfo culture, bool forced)
    {
        try
        {
            return EvaluateCore(text, culture, forced);
        }
        catch
        {
            return null;
        }
    }

    private static CalcResult? EvaluateCore(string? text, CultureInfo culture, bool forced)
    {
        if (text is null) return null;
        string s = text.Trim();
        if (s.Length == 0 || s.Length > MaxLength) return null;
        if (!forced && LooksLikeNonMath(s)) return null;

        bool commaDecimal = s.Contains(',') && !HasVariadicCall(s);
        var tokens = Lexer.Tokenize(s, commaDecimal);
        if (tokens is null) return null;

        var parser = new Parser(tokens);
        var outcome = parser.Run();
        if (!forced && !(parser.HasOperator && parser.HasDigitOrConstant)) return null;

        string? value = FormatOutcome(outcome, culture);
        if (value is null) return null;
        return new CalcResult(value, Render(tokens) + " =");
    }

    private static string? FormatOutcome(Outcome o, CultureInfo culture)
    {
        var v = o.Value;
        if (o.TargetBase != 0)
        {
            if (v.Unit is not null) return null;
            double d = v.Amount;
            if (d != Math.Floor(d) || Math.Abs(d) > 9007199254740992.0) return null;
            long n = (long)Math.Abs(d);
            string neg = d < 0 ? "-" : "";
            return o.TargetBase switch
            {
                16 => neg + "0x" + n.ToString("X", CultureInfo.InvariantCulture),
                2 => neg + "0b" + Convert.ToString(n, 2),
                8 => neg + "0o" + Convert.ToString(n, 8),
                _ => neg + n.ToString(CultureInfo.InvariantCulture),
            };
        }

        if (o.TargetUnit is { } target)
        {
            if (v.Unit is null || v.Unit.Category != target.Category) return null;
            double amount = ReferenceEquals(v.Unit, target) ? v.Amount : target.FromBase(v.Unit.ToBase(v.Amount));
            if (!double.IsFinite(amount)) return null;
            return NumberFormatter.Format(amount, culture) + " " + target.Symbol;
        }

        if (!double.IsFinite(v.Amount)) return null;
        string num = NumberFormatter.Format(v.Amount, culture);
        return v.Unit is null ? num : num + " " + v.Unit.Symbol;
    }

    // ---- heurística de búsqueda global --------------------------------------------------------------------

    /// <summary>
    /// Descarta sin prefijo lo que parsea como cuenta pero es otra cosa: fechas "12/03" (dos números de 1-2 dígitos
    /// con día/mes plausibles, con o sin año), y secuencias de dígitos con guiones sin espacios ("2024-12-03",
    /// "555-1234", "12-03"); "10-5" (dos grupos de ≤3 dígitos sin ceros a la izquierda) sí es resta.
    /// Con el prefijo "=" nada de esto aplica.
    /// </summary>
    internal static bool LooksLikeNonMath(string s)
    {
        if (s.Contains('/') && IsDateLike(s)) return true;
        if (s.Contains('-') && IsHyphenIdentifier(s)) return true;
        return false;
    }

    private static bool IsDateLike(string s)
    {
        var parts = s.Split('/');
        if (parts.Length is < 2 or > 3) return false;
        foreach (var p in parts) if (p.Length == 0 || !p.All(char.IsAsciiDigit)) return false;
        if (parts[0].Length > 2 || parts[1].Length > 2) return false;
        if (parts.Length == 3 && parts[2].Length is < 2 or > 4) return false;
        int a = int.Parse(parts[0], CultureInfo.InvariantCulture), b = int.Parse(parts[1], CultureInfo.InvariantCulture);
        return (a is >= 1 and <= 31 && b is >= 1 and <= 12) || (a is >= 1 and <= 12 && b is >= 1 and <= 31);
    }

    private static bool IsHyphenIdentifier(string s)
    {
        foreach (char c in s) if (c != '-' && !char.IsAsciiDigit(c)) return false;
        var parts = s.Split('-');
        foreach (var p in parts) if (p.Length == 0) return false; // "5-", "--3": que decida el parser
        if (parts.Length != 2) return true;
        foreach (var p in parts) if (p.Length > 3 || (p.Length > 1 && p[0] == '0')) return true;
        return false;
    }

    private static bool HasVariadicCall(string s)
    {
        foreach (var name in (ReadOnlySpan<string>)["min", "max"])
        {
            int from = 0;
            while (true)
            {
                int i = s.IndexOf(name, from, StringComparison.OrdinalIgnoreCase);
                if (i < 0) break;
                int j = i + name.Length;
                while (j < s.Length && char.IsWhiteSpace(s[j])) j++;
                if (j < s.Length && s[j] == '(') return true;
                from = i + name.Length;
            }
        }
        return false;
    }

    // ---- expresión normalizada ----------------------------------------------------------------------------

    private static string Render(List<Token> tokens)
    {
        var sb = new StringBuilder(tokens.Count * 3);
        Token? prev = null;
        foreach (var t in tokens)
        {
            if (t.Kind == TokenKind.End) break;
            bool prevIsValue = prev is not null && IsValueEnd(prev);
            if (prev is { Kind: TokenKind.Slash, Role: TokenRole.UnitSlash }) prevIsValue = false;
            switch (t.Kind)
            {
                case TokenKind.Number:
                case TokenKind.Ident when t.Role == TokenRole.None:
                    if (prevIsValue && !(t.Kind == TokenKind.Ident && t.Text == "°")
                        && !(prev!.Kind == TokenKind.Ident && prev.Text == "°")) sb.Append(' ');
                    sb.Append(t.Kind == TokenKind.Ident ? t.Text : t.Lexeme);
                    break;
                case TokenKind.Ident: // palabra clave (to/in/a/en/mod)
                    sb.Append(' ').Append(t.Text).Append(' ');
                    break;
                case TokenKind.Plus:
                case TokenKind.Minus:
                    if (prevIsValue) sb.Append(' ').Append(t.Text).Append(' ');
                    else sb.Append(t.Text);
                    break;
                case TokenKind.Star: sb.Append(" × "); break;
                case TokenKind.Slash:
                    if (t.Role == TokenRole.UnitSlash) sb.Append('/'); else sb.Append(" ÷ ");
                    break;
                case TokenKind.Percent:
                    if (t.Role == TokenRole.BinaryPercent) sb.Append(" mod "); else sb.Append('%');
                    break;
                case TokenKind.Caret: sb.Append('^'); break;
                case TokenKind.Bang: sb.Append('!'); break;
                case TokenKind.LParen: sb.Append('('); break;
                case TokenKind.RParen: sb.Append(')'); break;
                case TokenKind.Comma: sb.Append(", "); break;
            }
            prev = t;
        }
        return sb.ToString();
    }

    private static bool IsValueEnd(Token t) => t.Kind switch
    {
        TokenKind.Number or TokenKind.RParen or TokenKind.Bang => true,
        TokenKind.Percent => t.Role != TokenRole.BinaryPercent,
        TokenKind.Ident => t.Role == TokenRole.None,
        _ => false,
    };
}
