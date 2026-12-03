using System.Globalization;
using System.Text;

namespace ZeroStart.Core.Snippets;

/// <summary>
/// Expande los placeholders de un snippet: <c>{date}</c> (fecha corta de la cultura), <c>{time}</c> (HH:mm) y
/// <c>{clipboard}</c> (texto actual del portapapeles o vacío). <c>{{</c> y <c>}}</c> escapan las llaves; un
/// placeholder desconocido o una llave suelta quedan literales. El getter del portapapeles solo se llama si el
/// placeholder aparece (y una sola vez por expansión).
/// </summary>
public static class SnippetTemplate
{
    public static string Expand(string text, DateTime now, CultureInfo culture, Func<string?> clipboard)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(culture);
        ArgumentNullException.ThrowIfNull(clipboard);
        if (text.AsSpan().IndexOfAny('{', '}') < 0) return text;

        var sb = new StringBuilder(text.Length + 16);
        string? clip = null;
        bool clipRead = false;
        int i = 0;
        while (i < text.Length)
        {
            char c = text[i];
            if (c == '{')
            {
                if (i + 1 < text.Length && text[i + 1] == '{') { sb.Append('{'); i += 2; continue; }
                int close = text.IndexOf('}', i + 1);
                if (close > 0)
                {
                    ReadOnlySpan<char> name = text.AsSpan(i + 1, close - i - 1);
                    if (name.SequenceEqual("date")) { sb.Append(now.ToString("d", culture)); i = close + 1; continue; }
                    if (name.SequenceEqual("time")) { sb.Append(now.ToString("HH:mm", CultureInfo.InvariantCulture)); i = close + 1; continue; }
                    if (name.SequenceEqual("clipboard"))
                    {
                        if (!clipRead) { clip = clipboard(); clipRead = true; }
                        sb.Append(clip ?? "");
                        i = close + 1;
                        continue;
                    }
                }
                sb.Append('{');
                i++;
            }
            else if (c == '}')
            {
                sb.Append('}');
                i += (i + 1 < text.Length && text[i + 1] == '}') ? 2 : 1;
            }
            else
            {
                sb.Append(c);
                i++;
            }
        }
        return sb.ToString();
    }
}
