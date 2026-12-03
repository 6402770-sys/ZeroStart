using System.Globalization;
using System.Text;

namespace ZeroStart.Core.Calc;

internal enum TokenKind { Number, Ident, Plus, Minus, Star, Slash, Caret, LParen, RParen, Comma, Bang, Percent, End }

/// <summary>Rol que el parser le asigna a un token (para re-renderizar la expresión normalizada).</summary>
internal enum TokenRole { None, BinaryPercent, Keyword, UnitSlash }

internal sealed class Token(TokenKind kind, string lexeme, string text, double value = 0)
{
    public TokenKind Kind { get; } = kind;
    /// <summary>Texto original tal como lo tipeó el usuario.</summary>
    public string Lexeme { get; } = lexeme;
    /// <summary>Identificadores: minúsculas y sin diacríticos ("kilómetros" → "kilometros").</summary>
    public string Text { get; } = text;
    public double Value { get; } = value;
    public TokenRole Role { get; set; }
}

/// <summary>Tokenizador. Devuelve null ante cualquier carácter desconocido o número inválido.</summary>
internal static class Lexer
{
    public static List<Token>? Tokenize(string s, bool commaIsDecimal)
    {
        var tokens = new List<Token>(16);
        int i = 0, n = s.Length;
        while (i < n)
        {
            char c = s[i];
            if (char.IsWhiteSpace(c)) { i++; continue; }

            if (char.IsAsciiDigit(c) || ((c == '.' || (commaIsDecimal && c == ',')) && i + 1 < n && char.IsAsciiDigit(s[i + 1])))
            {
                var t = LexNumber(s, ref i, commaIsDecimal);
                if (t is null) return null;
                tokens.Add(t);
                continue;
            }

            if (c == '°' || c == 'º') { tokens.Add(new Token(TokenKind.Ident, c.ToString(), "°")); i++; continue; }

            if (char.IsLetter(c))
            {
                int start = i++;
                while (i < n && char.IsLetterOrDigit(s[i])) i++;
                string lex = s.Substring(start, i - start);
                tokens.Add(new Token(TokenKind.Ident, lex, Normalize(lex)));
                continue;
            }

            TokenKind? k = c switch
            {
                '+' => TokenKind.Plus,
                '-' or '−' => TokenKind.Minus,
                '*' or '×' or '·' => TokenKind.Star,
                '/' or '÷' => TokenKind.Slash,
                '^' => TokenKind.Caret,
                '(' => TokenKind.LParen,
                ')' => TokenKind.RParen,
                ',' => TokenKind.Comma,
                '!' => TokenKind.Bang,
                '%' => TokenKind.Percent,
                _ => null,
            };
            if (k is null) return null;
            tokens.Add(new Token(k.Value, c.ToString(), c.ToString()));
            i++;
        }
        tokens.Add(new Token(TokenKind.End, "", ""));
        return tokens;
    }

    private static Token? LexNumber(string s, ref int i, bool commaIsDecimal)
    {
        int n = s.Length, start = i;

        // Literales 0x / 0b / 0o.
        if (s[i] == '0' && i + 2 < n)
        {
            char p = char.ToLowerInvariant(s[i + 1]);
            int radix = p switch { 'x' => 16, 'b' => 2, 'o' => 8, _ => 0 };
            if (radix != 0 && DigitValue(s[i + 2]) is int d0 && d0 < radix)
            {
                int j = i + 2;
                ulong acc = 0;
                int count = 0;
                while (j < n && DigitValue(s[j]) is int d && d < radix)
                {
                    if (++count > 16 && radix == 16) return null;
                    if (acc > (ulong.MaxValue - (ulong)d) / (ulong)radix) return null;
                    acc = acc * (ulong)radix + (ulong)d;
                    j++;
                }
                i = j;
                return new Token(TokenKind.Number, s.Substring(start, j - start), "", (double)acc);
            }
        }

        var sb = new StringBuilder(16);
        while (i < n && char.IsAsciiDigit(s[i])) sb.Append(s[i++]);
        if (i + 1 < n && (s[i] == '.' || (commaIsDecimal && s[i] == ',')) && char.IsAsciiDigit(s[i + 1]))
        {
            sb.Append('.');
            i++;
            while (i < n && char.IsAsciiDigit(s[i])) sb.Append(s[i++]);
        }
        if (sb.Length > 0 && sb[0] == '.') sb.Insert(0, '0');
        if (i < n && (s[i] == 'e' || s[i] == 'E'))
        {
            int j = i + 1;
            if (j < n && (s[j] == '+' || s[j] == '-')) j++;
            if (j < n && char.IsAsciiDigit(s[j]))
            {
                sb.Append('e');
                for (int k = i + 1; k < j; k++) sb.Append(s[k]);
                while (j < n && char.IsAsciiDigit(s[j])) sb.Append(s[j++]);
                i = j;
            }
        }
        if (!double.TryParse(sb.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) || !double.IsFinite(v))
            return null;
        return new Token(TokenKind.Number, s.Substring(start, i - start), "", v);
    }

    private static int? DigitValue(char c) =>
        c is >= '0' and <= '9' ? c - '0'
        : c is >= 'a' and <= 'f' ? c - 'a' + 10
        : c is >= 'A' and <= 'F' ? c - 'A' + 10
        : null;

    internal static string Normalize(string s)
    {
        string lower = s.ToLowerInvariant();
        bool ascii = true;
        foreach (char ch in lower) if (ch > 127) { ascii = false; break; }
        if (ascii) return lower;
        var sb = new StringBuilder(lower.Length);
        foreach (char ch in lower.Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark) sb.Append(ch);
        return sb.ToString().Normalize(NormalizationForm.FormC);
    }
}
