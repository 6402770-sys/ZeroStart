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
    private const float JumpPenalty = 2.0f;      // abrir un chunk nuevo tras uno de >=2 caracteres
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
    /// Score en [0,1], 0 = sin coincidencia. Exacto = 1.0; prefijo en [0.9, 0.99); contigua desde inicio de palabra en [0.885, 0.895); el resto &lt; 0.885 según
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

        // Contigua desde un inicio de palabra (en 0 ya es prefijo): justo debajo de los prefijos.
        for (int from = 1; from <= n - m;)
        {
            int k = c[from..].IndexOf(normalizedQuery);
            if (k < 0) break;
            from += k;
            if (bonus[from] == PreparedText.BonusWord) return 0.885f + 0.01f * ratio;
            from++;
        }

        // DP con dos estados por celda: D1 = el match en j es una inicial suelta (chunk de 1 en inicio de
        // palabra/camel); Dk = cualquier otro (chunk contiguo de >=2, o caracter suelto sin bonus).
        // M1/Mk = mejor valor hasta j contando huecos. Abrir un chunk nuevo desde Dk resta JumpPenalty;
        // desde D1 no, así las iniciales ("vsc") siguen fuertes.
        float[]? rented = null;
        Span<float> buf = n <= StackLimit ? stackalloc float[StackLimit * 8] : (rented = ArrayPool<float>.Shared.Rent(n * 8));
        try
        {
            Span<float> pD1 = buf[..n], pDk = buf.Slice(n, n), pM1 = buf.Slice(2 * n, n), pMk = buf.Slice(3 * n, n);
            Span<float> cD1 = buf.Slice(4 * n, n), cDk = buf.Slice(5 * n, n), cM1 = buf.Slice(6 * n, n), cMk = buf.Slice(7 * n, n);

            for (int i = 0; i < m; i++)
            {
                char qc = normalizedQuery[i];
                float gap = i == m - 1 ? GapTrailing : GapInner;
                float run1 = NegInf, runK = NegInf;
                for (int j = 0; j < n; j++)
                {
                    float d1 = NegInf, dk = NegInf;
                    if (c[j] == qc)
                    {
                        float b = bonus[j] == PreparedText.BonusWord ? WordBonus : bonus[j] == PreparedText.BonusCamel ? CamelBonus : 0f;
                        if (i == 0)
                        {
                            d1 = j * GapLeading + BaseMatch + b;
                        }
                        else
                        {
                            if (j > 0)
                                dk = (pD1[j - 1] > pDk[j - 1] ? pD1[j - 1] : pDk[j - 1]) + Consecutive;
                            if (j > 1)
                            {
                                // Chunk nuevo: el match anterior termina antes de j-1 (lo adyacente siempre es contiguo).
                                float from1 = pM1[j - 2] + BaseMatch + b;
                                float fromK = pMk[j - 2] + BaseMatch + b - JumpPenalty;
                                d1 = from1 > fromK ? from1 : fromK;
                            }
                        }
                        // Un caracter suelto fuera de inicio de palabra no es una inicial: saltar desde él también paga.
                        if (b == 0f) { if (d1 > dk) dk = d1; d1 = NegInf; }
                    }
                    cD1[j] = d1;
                    cDk[j] = dk;
                    float m1 = run1 + gap; if (d1 > m1) m1 = d1;
                    float mk = runK + gap; if (dk > mk) mk = dk;
                    cM1[j] = m1; cMk[j] = mk;
                    run1 = m1; runK = mk;
                }
                var t = pD1; pD1 = cD1; cD1 = t;
                t = pDk; pDk = cDk; cDk = t;
                t = pM1; pM1 = cM1; cM1 = t;
                t = pMk; pMk = cMk; cMk = t;
            }

            float raw = pM1[n - 1] > pMk[n - 1] ? pM1[n - 1] : pMk[n - 1];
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
