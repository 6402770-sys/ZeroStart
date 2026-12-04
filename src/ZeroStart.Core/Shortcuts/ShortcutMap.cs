using ZeroStart.Core.Search;
using ZeroStart.Core.Settings;

namespace ZeroStart.Core.Shortcuts;

/// <summary>
/// Valores efectivos (override del usuario o default) de prefijos y atajos. Se reconstruye cuando cambian los
/// settings y dispara <see cref="Changed"/> solo si algún valor efectivo cambió. Un override inválido o en
/// conflicto (archivo editado a mano) se ignora y queda el default.
/// </summary>
public sealed class ShortcutMap
{
    private sealed class Snapshot
    {
        public required Dictionary<string, string> Prefixes { get; init; }
        public required Dictionary<string, string> ActionTexts { get; init; }
        public required Dictionary<string, Shortcut> Actions { get; init; }
        public required Dictionary<string, IReadOnlyList<string>> PrefixLists { get; init; }
        public required (string Prefix, string Id)[] Chips { get; init; }
        public required string Signature { get; init; }
    }

    private readonly object _gate = new();
    private volatile Snapshot _snap;

    /// <summary>Instancia fija con los defaults (para tests y providers sin settings).</summary>
    public static ShortcutMap Default { get; } = new();

    public ShortcutMap(SettingsStore? store = null)
    {
        _snap = Build(store?.Current.Shortcuts);
        if (store is not null) store.Changed += s => Apply(s.Shortcuts);
    }

    /// <summary>Se dispara (en el hilo que guardó) cuando cambia algún prefijo o atajo efectivo.</summary>
    public event Action? Changed;

    public string Prefix(string id) => _snap.Prefixes[id];
    public IReadOnlyList<string> Prefixes(string id) => _snap.PrefixLists[id];
    public Shortcut For(string id) => _snap.Actions[id];

    /// <summary>El atajo efectivo o null si la acción no tiene ninguno (sin default y sin asignar).</summary>
    public Shortcut? Optional(string id) => _snap.Actions.GetValueOrDefault(id);
    public string ActionText(string id) => _snap.ActionTexts[id];
    public IReadOnlyDictionary<string, string> AllPrefixes => _snap.Prefixes;
    public IReadOnlyDictionary<string, string> AllActions => _snap.ActionTexts;

    /// <summary>Título del chip del prefijo con el que empieza <paramref name="text"/> (null si ninguno).</summary>
    public string? ChipFor(string text)
    {
        var s = text.AsSpan().TrimStart();
        foreach (var (prefix, id) in _snap.Chips)
            if (s.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return ShortcutCatalog.FindPrefix(id)?.Title; // el título sigue al idioma actual
        return null;
    }

    /// <summary>Valida <paramref name="value"/> como prefijo de <paramref name="id"/> contra el conjunto efectivo actual.</summary>
    public string? ValidatePrefix(string id, string? value) => ShortcutValidator.CheckPrefix(id, value, _snap.Prefixes);

    public string? ValidateAction(string id, string? value) => ShortcutValidator.CheckAction(id, value, _snap.ActionTexts);

    private void Apply(ShortcutSettings? settings)
    {
        bool changed;
        lock (_gate)
        {
            var next = Build(settings);
            changed = next.Signature != _snap.Signature;
            if (changed) _snap = next;
        }
        if (changed) Changed?.Invoke();
    }

    private static Snapshot Build(ShortcutSettings? settings)
    {
        var prefixes = new Dictionary<string, string>();
        foreach (var d in ShortcutCatalog.Prefixes) prefixes[d.Id] = d.Default;
        var actions = new Dictionary<string, string>();
        foreach (var d in ShortcutCatalog.Actions)
        {
            actions[d.Id] = ShortcutText.TryParse(d.Default, out var def) ? ShortcutText.Format(def) : "";
        }

        if (settings?.Prefixes is { } po)
            foreach (var d in ShortcutCatalog.Prefixes)
                if (po.TryGetValue(d.Id, out var v) && ShortcutValidator.CheckPrefix(d.Id, v, prefixes) is null)
                    prefixes[d.Id] = v;
        if (settings?.Actions is { } ao)
            foreach (var d in ShortcutCatalog.Actions)
                if (ao.TryGetValue(d.Id, out var v) && ShortcutValidator.CheckAction(d.Id, v, actions) is null)
                {
                    ShortcutText.TryParse(v, out var sc);
                    actions[d.Id] = ShortcutText.Format(sc);
                }

        var parsed = new Dictionary<string, Shortcut>();
        foreach (var (id, text) in actions)
            if (ShortcutText.TryParse(text, out var sc)) parsed[id] = sc; // sin atajo: no figura
        var lists = prefixes.ToDictionary(kv => kv.Key, kv => (IReadOnlyList<string>)[kv.Value]);
        var chips = ShortcutCatalog.Prefixes
            .Select(d => (Prefix: prefixes[d.Id], Id: d.Id))
            .OrderByDescending(c => c.Prefix.Length)
            .ToArray();
        string sig = string.Join('\u0001', prefixes.Select(kv => kv.Key + "=" + kv.Value))
            + '\u0002' + string.Join('\u0001', actions.Select(kv => kv.Key + "=" + kv.Value));
        return new Snapshot { Prefixes = prefixes, ActionTexts = actions, Actions = parsed, PrefixLists = lists, Chips = chips, Signature = sig };
    }
}
