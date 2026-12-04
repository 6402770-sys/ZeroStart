using ZeroStart.Core.Localization;
using System.Windows;
using System.Windows.Controls;
using Wpf.Ui.Controls;
using ZeroStart.Core.Settings;

namespace ZeroStart.App.Settings.Pages;

public partial class ClipboardPage : Page
{
    private readonly SettingsContext _ctx;
    private readonly ContentDialogHost _host;
    private readonly bool _loading = true;

    public ClipboardPage(SettingsContext ctx, ContentDialogHost host)
    {
        _ctx = ctx;
        _host = host;
        InitializeComponent();
        var c = ctx.Current.Clipboard;
        Enabled.IsChecked = c.Enabled;
        MaxEntries.Value = c.MaxEntries;
        MaxDays.Value = c.MaxDays;
        Excluded.SetItems(c.ExcludedApps);
        Excluded.ItemsChanged += items => _ctx.Update(s => s with { Clipboard = s.Clipboard with { ExcludedApps = items } });
        _loading = false;
    }

    private void Enabled_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        bool v = Enabled.IsChecked == true;
        _ctx.Update(s => s with { Clipboard = s.Clipboard with { Enabled = v } });
    }

    private void MaxEntries_Changed(object sender, NumberBoxValueChangedEventArgs args)
    {
        if (_loading || args.NewValue is not { } d) return;
        int v = (int)Math.Clamp(d, 50, 5000);
        _ctx.Update(s => s with { Clipboard = s.Clipboard with { MaxEntries = v } });
        ApplyRetention();
    }

    private void MaxDays_Changed(object sender, NumberBoxValueChangedEventArgs args)
    {
        if (_loading || args.NewValue is not { } d) return;
        int v = (int)Math.Clamp(d, 1, 365);
        _ctx.Update(s => s with { Clipboard = s.Clipboard with { MaxDays = v } });
        ApplyRetention();
    }

    private void ApplyRetention()
    {
        var store = _ctx.Clipboard;
        _ = Task.Run(() =>
        {
            try { store.ApplyRetention(); }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine("Clipboard retention: " + ex); }
        });
    }

    private async void Clear_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new ContentDialog(_host)
        {
            Title = L.T("¿Borrar el historial?", "Clear the history?"),
            Content = L.T("Las entradas fijadas se conservan.", "Pinned entries are kept."),
            PrimaryButtonText = L.T("Borrar", "Clear"),
            CloseButtonText = L.T("Cancelar", "Cancel"),
            DefaultButton = ContentDialogButton.Close,
            PrimaryButtonAppearance = ControlAppearance.Danger,
        };
        if (await dlg.ShowAsync() != ContentDialogResult.Primary) return;
        var store = _ctx.Clipboard;
        await Task.Run(() =>
        {
            try { store.ClearUnpinned(); }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine("Clipboard clear: " + ex); }
        });
    }
}
