using ZeroStart.Core.Localization;
using System.Windows;
using System.Windows.Controls;
using ZeroStart.Core.Windows;

namespace ZeroStart.App.Settings.Pages;

public partial class WindowsPage : Page
{
    private sealed record Row(string Id, string Title, string? Hotkey);

    private readonly SettingsContext _ctx;

    public WindowsPage(SettingsContext ctx)
    {
        _ctx = ctx;
        InitializeComponent();
        var map = ctx.Current.Windows.Hotkeys;
        List.ItemsSource = WindowCommandCatalog.All
            .Select(c => new Row(c.Id, c.Title, map.TryGetValue(c.Id, out var hk) && !string.IsNullOrWhiteSpace(hk) ? hk : null))
            .ToList();
    }

    private void Hotkey_Validating(object? sender, HotkeyValidatingEventArgs e)
    {
        if (((FrameworkElement)sender!).DataContext is not Row row) return;
        var s = _ctx.Current;
        foreach (var (id, hk) in s.Windows.Hotkeys)
        {
            if (id == row.Id || !string.Equals(hk, e.Value, StringComparison.OrdinalIgnoreCase)) continue;
            e.Error = L.T($"Ya lo usa «{WindowCommandCatalog.Find(id)?.Title ?? id}»", $"Already used by «{WindowCommandCatalog.Find(id)?.Title ?? id}»");
            return;
        }
        if (string.Equals(s.General.AlternateHotkey, e.Value, StringComparison.OrdinalIgnoreCase))
            e.Error = L.T("Ya es el atajo alternativo de ZeroStart", "Already ZeroStart's alternative shortcut");
    }

    private void Hotkey_Committed(object? sender, string? value)
    {
        if (((FrameworkElement)sender!).DataContext is not Row row) return;
        _ctx.Update(s =>
        {
            var d = new Dictionary<string, string>(s.Windows.Hotkeys);
            if (string.IsNullOrWhiteSpace(value)) d.Remove(row.Id); else d[row.Id] = value;
            return s with { Windows = s.Windows with { Hotkeys = d } };
        });
    }
}
