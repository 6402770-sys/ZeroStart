using System.Buffers;
using System.Globalization;
using System.Text;

namespace ZeroStart.Core.Search;

/// <summary>
/// Candidato preparado una sola vez (minúsculas, sin diacríticos, con posiciones de inicio de palabra).
/// Los providers lo guardan junto a cada item para que <see cref="FuzzyMatcher.Score"/> no aloque.
/// </summary>
public readonly struct PreparedText
{
    // Clases de bonus por posición: 0 ninguno, 1 límite camelCase, 2 inicio de palabra.
    internal const byte BonusNone = 0, BonusCamel = 1, BonusWord = 2;

    private PreparedText(string normalized, byte[] bonus, ulong mask)
    {
        Normalized = normalized;
        Bonus = bonus;
        Mask = mask;
    }

    /// <summary>Texto normalizado (misma longitud que el original). Null solo en default.</summary>
    public string? Normalized { get; }
    internal byte[]? Bonus { get; }
    internal ulong Mask { get; }

    public int Length => Normalized?.Length ?? 0;

    public static PreparedText Create(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        int n = text.Length;
        var chars = new char[n];
        var bonus = new byte[n];
        ulong mask = 0;
        for (int i = 0; i < n; i++)
        {
            char o = text[i];
            char c = FuzzyMatcher.NormalizeChar(o);
            chars[i] = c;
            mask |= FuzzyMatcher.MaskBit(c);

            if (!char.IsLetterOrDigit(o)) continue;
            if (i == 0) { bonus[i] = BonusWord; continue; }
            char p = text[i - 1];
            if (!char.IsLetterOrDigit(p)) { bonus[i] = BonusWord; continue; }
            if (char.IsUpper(o))
            {
                bool nextLower = i + 1 < n && char.IsLower(text[i + 1]);
                if (char.IsLower(p) || char.IsDigit(p) || (char.IsUpper(p) && nextLower)) bonus[i] = BonusCamel;
            }
        }
        return new PreparedText(new string(chars), bonus, mask);
    }
}

/// <summary>Fuzzy por subsecuencia, sin allocations por llamada (stackalloc / ArrayPool).</summary>
public static class FuzzyMatcher
{
    private const float NegInf = -1e9f;
    private const float BaseMatch = 1.0f;
    private const float WordBonus = 1.0f;
    private const float CamelBonus = 0.8f;
    private const float Consecutive = 2.0f;      // base + bonus de contigüidad (= máximo por caracter)
    private const float GapLeading = -0.005f;
    private const float GapInner = -0.01f;
    private const float GapTrailing = -0.005f;
    private const int StackLimit = 256;

    /// <summary>Normaliza la consulta igual que los candidatos (minúsculas, sin diacríticos, recortada).</summary>
    public static string NormalizeQuery(string? query)
    {
        if (string.IsNullOrEmpty(query)) return string.Empty;
        ReadOnlySpan<char> s = query.AsSpan().Trim();
        return string.Create(s.Length, s, static (dest, src) =>
        {
            for (int i = 0; i < src.Length; i++) dest[i] = NormalizeChar(src[i]);
        });
    }

    /// <summary>
    /// Score en [0,1], 0 = sin coincidencia. Exacto = 1.0; prefijo en [0.9, 0.99); el resto &lt; 0.9 según
    /// inicios de palabra, contigüidad y huecos, con leve preferencia por candidatos cortos.
    /// </summary>
    public static float Score(ReadOnlySpan<char> normalizedQuery, in PreparedText candidate)
    {
        string? cs = candidate.Normalized;
        int m = normalizedQuery.Length;
        if (cs is null || m == 0) return 0f;
        int n = cs.Length;
        if (m > n) return 0f;
        ReadOnlySpan<char> c = cs;

        if (m == n) return c.SequenceEqual(normalizedQuery) ? 1f : 0f;

        // Descarte rápido por máscara de caracteres.
        ulong qm = 0;
        for (int i = 0; i < m; i++) qm |= MaskBit(normalizedQuery[i]);
        if ((qm & ~candidate.Mask) != 0) return 0f;

        // Descarte por subsecuencia (greedy, O(n)).
        int qi = 0;
        for (int j = 0; j < n && qi < m; j++)
            if (c[j] == normalizedQuery[qi]) qi++;
        if (qi < m) return 0f;

        float ratio = (float)m / n;
        if (c.StartsWith(normalizedQuery)) return 0.9f + 0.09f * ratio;

        byte[] bonus = candidate.Bonus!;
        float[]? rented = null;
        Span<float> buf = n <= StackLimit ? stackalloc float[StackLimit * 4] : (rented = ArrayPool<float>.Shared.Rent(n * 4));
        try
        {
            Span<float> prevD = buf[..n], prevM = buf.Slice(n, n), curD = buf.Slice(2 * n, n), curM = buf.Slice(3 * n, n);

            for (int i = 0; i < m; i++)
            {
                char qc = normalizedQuery[i];
                float gap = i == m - 1 ? GapTrailing : GapInner;
                float runM = NegInf;
                for (int j = 0; j < n; j++)
                {
                    float d = NegInf;
                    if (c[j] == qc)
                    {
                        float b = bonus[j] == PreparedText.BonusWord ? WordBonus : bonus[j] == PreparedText.BonusCamel ? CamelBonus : 0f;
                        if (i == 0)
                        {
                            d = j * GapLeading + BaseMatch + b;
                        }
                        else if (j > 0)
                        {
                            float viaM = prevM[j - 1] + BaseMatch + b;
                            float viaD = prevD[j - 1] + Consecutive;
                            d = viaM > viaD ? viaM : viaD;
                        }
                    }
                    curD[j] = d;
                    float mm = runM + gap;
                    if (d > mm) mm = d;
                    curM[j] = mm;
                    runM = mm;
                }
                var tD = prevD; prevD = curD; curD = tD;
                var tM = prevM; prevM = curM; curM = tM;
            }

            float raw = prevM[n - 1];
            if (raw < -1e8f) return 0f;
            float s = raw / (Consecutive * m);
            if (s > 1f) s = 1f;
            if (s < 0.01f) s = 0.01f;
            return 0.88f * s * (0.97f + 0.03f * ratio);
        }
        finally
        {
            if (rented is not null) ArrayPool<float>.Shared.Return(rented);
        }
    }

    internal static ulong MaskBit(char c)
    {
        if (c >= 'a' && c <= 'z') return 1UL << (c - 'a');
        if (c >= '0' && c <= '9') return 1UL << (26 + (c - '0'));
        return 1UL << (36 + (c % 28));
    }

    /// <summary>Minúscula y sin diacríticos, 1:1 en longitud (conserva posiciones).</summary>
    internal static char NormalizeChar(char c)
    {
        if (c < 128) return c is >= 'A' and <= 'Z' ? (char)(c + 32) : c;
        if (char.IsSurrogate(c)) return c;
        Span<char> buf = stackalloc char[8];
        ReadOnlySpan<char> src = new(in c);
        if (src.TryNormalize(buf, out int written, NormalizationForm.FormD) && written > 0
            && CharUnicodeInfo.GetUnicodeCategory(buf[0]) != UnicodeCategory.NonSpacingMark)
            return char.ToLowerInvariant(buf[0]);
        return char.ToLowerInvariant(c);
    }
}
