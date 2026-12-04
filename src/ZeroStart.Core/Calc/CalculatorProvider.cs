using ZeroStart.Core.Localization;
using ZeroStart.Core.Shortcuts;
using System.Globalization;
using ZeroStart.Core.Clipboard;
using ZeroStart.Core.Search;

namespace ZeroStart.Core.Calc;

/// <summary>
/// Calculadora y conversiones. Con el prefijo "=" evalúa cualquier expresión que parsee; sin prefijo solo responde
/// si el texto completo es claramente matemático (hay operador/función/conversión y número o constante).
/// </summary>
public sealed class CalculatorProvider : ISearchProvider
{
    public const string ResultId = "calc:result";
    public const string CalculatorGlyph = "";

    private readonly ShortcutMap _map;

    private readonly IClipboardWriter _clipboard;
    private readonly Func<CultureInfo> _culture;

    /// <param name="clipboard">Destino de las acciones de copiar.</param>
    /// <param name="culture">Cultura de salida; null = <see cref="CultureInfo.CurrentCulture"/> al momento de consultar.</param>
    public CalculatorProvider(IClipboardWriter clipboard, Func<CultureInfo>? culture = null, ShortcutMap? map = null)
    {
        _clipboard = clipboard;
        _culture = culture ?? (() => CultureInfo.CurrentCulture);
        _map = map ?? ShortcutMap.Default;
    }

    public string Id => "calc";
    public IReadOnlyList<string> Prefixes => _map.Prefixes(ShortcutIds.PrefixCalculator);
    public bool ParticipatesInGlobalSearch => true;
    public double Weight => 1.0;
    public int MaxResults => 1;
    public bool IsFallback => false;

    public ValueTask<IReadOnlyList<SearchResult>> QueryAsync(Query q, CancellationToken ct)
    {
        try
        {
            if (ct.IsCancellationRequested) return Empty();
            var r = CalculatorEngine.Evaluate(q.Text, _culture(), forced: q.Prefix is not null);
            if (r is null) return Empty();

            string expression = r.Expression.EndsWith(" =", StringComparison.Ordinal) ? r.Expression[..^2] : r.Expression;
            string title = r.Value;
            var result = new SearchResult(
                ResultId,
                title,
                r.Expression,
                IconRef.FromGlyph(CalculatorGlyph),
                SearchSections.Calculator,
                1.0,
                [
                    new ResultAction(L.T("Copiar resultado", "Copy result"), new Shortcut(false, false, false, "Enter"), _ => _clipboard.SetTextAsync(title)),
                    new ResultAction(L.T("Copiar expresión", "Copy expression"), _map.For(ShortcutIds.CopyExtra), _ => _clipboard.SetTextAsync(expression)),
                ]);
            return new ValueTask<IReadOnlyList<SearchResult>>([result]);
        }
        catch
        {
            return Empty();
        }
    }

    private static ValueTask<IReadOnlyList<SearchResult>> Empty() => new([]);
}
