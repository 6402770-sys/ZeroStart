using ZeroStart.Core.Settings;

namespace ZeroStart.Core.Snippets;

/// <summary>
/// Detecta, sobre lo que el usuario va tipeando, si el buffer termina en la keyword de algún snippet.
/// Lógica pura, sin Win32. Un solo hilo. El buffer es acotado (<see cref="Capacity"/> caracteres) y vive solo en
/// memoria: nunca se loguea ni se persiste.
/// </summary>
public sealed class SnippetMatcher
{
    public const int Capacity = 64;

    private readonly Snippet[] _snippets; // por largo de keyword descendente
    private readonly char[] _buffer = new char[Capacity];
    private int _count;

    /// <summary>
    /// Las keywords vacías, con espacios/control o de más de <c>Capacity - 1</c> caracteres (no cabrían junto al
    /// caracter de frontera) se ignoran. Comparación ordinal (sensible a mayúsculas).
    /// </summary>
    public SnippetMatcher(IEnumerable<Snippet> snippets)
    {
        ArgumentNullException.ThrowIfNull(snippets);
        _snippets = snippets.Where(s => IsUsable(s.Keyword)).OrderByDescending(s => s.Keyword.Length).ToArray();
    }

    public int SnippetCount => _snippets.Length;

    /// <summary>Caracteres actualmente en el buffer (para tests).</summary>
    public int BufferLength => _count;

    public void Append(char c)
    {
        if (_count == Capacity)
        {
            Array.Copy(_buffer, 1, _buffer, 0, Capacity - 1);
            _count--;
        }
        _buffer[_count++] = c;
    }

    public void Backspace()
    {
        if (_count > 0) _count--;
    }

    public void Reset() => _count = 0;

    /// <summary>
    /// true si el buffer termina en una keyword. Si empieza con letra o dígito, el caracter anterior no puede ser
    /// letra/dígito. Gana la keyword más larga. Al matchear, resetea el buffer.
    /// </summary>
    public bool TryMatch(out Snippet snippet)
    {
        var span = new ReadOnlySpan<char>(_buffer, 0, _count);
        foreach (var s in _snippets)
        {
            string kw = s.Keyword;
            if (kw.Length > _count || !span.EndsWith(kw.AsSpan(), StringComparison.Ordinal)) continue;
            if (char.IsLetterOrDigit(kw[0]))
            {
                int before = _count - kw.Length - 1;
                if (before >= 0 && char.IsLetterOrDigit(_buffer[before])) continue;
            }
            snippet = s;
            _count = 0;
            return true;
        }
        snippet = null!;
        return false;
    }

    private static bool IsUsable(string? keyword)
    {
        if (string.IsNullOrEmpty(keyword) || keyword.Length > Capacity - 1) return false;
        foreach (char c in keyword)
            if (char.IsWhiteSpace(c) || char.IsControl(c)) return false;
        return true;
    }
}
