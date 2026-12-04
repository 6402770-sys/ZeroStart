namespace ZeroStart.Core.Localization;

/// <summary>
/// Valor derivado de textos localizados (catálogos), construido una vez por idioma. Si el idioma cambia (tests, o <see cref="L.Set"/>
/// después del primer uso) se reconstruye en vez de quedar con los textos del idioma anterior. Sin locks: dos hilos pueden construirlo
/// a la vez y gana cualquiera; el resultado es el mismo.
/// </summary>
public sealed class LangCache<T>(Func<T> build) where T : class
{
    private sealed record Entry(Lang Lang, T Value);

    private volatile Entry? _entry;

    public T Value
    {
        get
        {
            var e = _entry;
            if (e is not null && e.Lang == L.Current) return e.Value;
            var lang = L.Current;
            var value = build();
            _entry = new Entry(lang, value);
            return value;
        }
    }
}
