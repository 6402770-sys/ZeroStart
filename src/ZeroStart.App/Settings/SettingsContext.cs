using ZeroStart.Core.Apps;
using ZeroStart.Core.Clipboard;
using ZeroStart.Core.Files;
using ZeroStart.Core.Input;
using ZeroStart.Core.Settings;

namespace ZeroStart.App.Settings;

/// <summary>Servicios que las páginas de configuración necesitan (se pasan a mano: sin contenedor en las páginas).</summary>
public sealed class SettingsContext(SettingsStore store, IAppCatalog catalog, FileIndexer indexer, ClipboardStore clipboard,
    IHotkeySuspender? hotkeys, ZeroStart.Core.Shortcuts.ShortcutMap shortcuts, ElevatedHookService elevatedHook)
{
    public SettingsStore Store { get; } = store;
    public IAppCatalog Catalog { get; } = catalog;
    public FileIndexer Indexer { get; } = indexer;
    public ClipboardStore Clipboard { get; } = clipboard;
    public IHotkeySuspender? Hotkeys { get; } = hotkeys;
    public ZeroStart.Core.Shortcuts.ShortcutMap Shortcuts { get; } = shortcuts;
    public ElevatedHookService ElevatedHook { get; } = elevatedHook;

    /// <summary>App a seleccionar al abrir "Apps y categorías" (la consume la página).</summary>
    public string? PendingAppId { get; set; }

    /// <summary>La página Apps ya está abierta y hay que seleccionar otra app.</summary>
    public event Action<string>? SelectAppRequested;

    /// <summary>Avisa a la página Apps abierta; si no hay ninguna, deja la app pendiente para cuando se cree.</summary>
    public void RequestSelectApp(string appId)
    {
        if (SelectAppRequested is null) PendingAppId = appId;
        else SelectAppRequested(appId);
    }

    public AppSettings Current => Store.Current;
    public void Update(Func<AppSettings, AppSettings> change) => Store.Update(change);
}
