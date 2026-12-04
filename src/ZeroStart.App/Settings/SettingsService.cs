using System.Windows;
using ZeroStart.Core.Apps;
using ZeroStart.Core.Clipboard;
using ZeroStart.Core.Files;
using ZeroStart.Core.Input;
using ZeroStart.Core.Settings;
using ZeroStart.Platform.Memory;
using ZeroStart.Platform.Windowing;

namespace ZeroStart.App.Settings;

/// <summary>
/// Instancia única de la ventana de configuración, creada a demanda. Al cerrarla se suelta la referencia y se hace un
/// GC compactante + trim del working set (como TrimService) para devolver la RAM. Nada corre mientras está cerrada.
/// </summary>
public sealed class SettingsService(SettingsStore store, IAppCatalog catalog, FileIndexer indexer, ClipboardStore clipboard,
    ZeroStart.Core.Shortcuts.ShortcutMap shortcuts, ElevatedHookService elevatedHook)
    : ISettingsLauncher
{
    private SettingsWindow? _window;
    private SettingsContext? _ctx;

    /// <summary>Lo asigna App cuando existe el servicio de atajos globales.</summary>
    public IHotkeySuspender? Hotkeys { get; set; }

    public void Open(SettingsPage page = SettingsPage.General, string? appId = null)
    {
        var dispatcher = Application.Current.Dispatcher;
        if (!dispatcher.CheckAccess()) { dispatcher.BeginInvoke(() => Open(page, appId)); return; }

        if (_window is null)
        {
            _ctx = new SettingsContext(store, catalog, indexer, clipboard, Hotkeys, shortcuts, elevatedHook) { PendingAppId = appId };
            HotkeyBox.DefaultSuspender = Hotkeys;
            _window = new SettingsWindow(_ctx, page);
            _window.Closed += OnClosed;
            _window.Show();
        }
        else
        {
            if (_window.WindowState == WindowState.Minimized) _window.WindowState = WindowState.Normal;
            _window.NavigateTo(page);
            if (appId is not null) _ctx!.RequestSelectApp(appId);
        }
        _window.Activate();
        ForegroundWindow.BringToFront(_window.Handle);
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        _window = null;
        _ctx = null;
        HotkeyBox.DefaultSuspender = null;
        // Cuando el dispatcher esté libre: ya nadie referencia la ventana.
        Application.Current.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, () =>
        {
            GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true);
            WorkingSet.Trim();
        });
    }
}
