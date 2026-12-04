using ZeroStart.Core.Localization;
using System.Windows;
using System.Windows.Controls;

namespace ZeroStart.App.Settings.Pages;

public partial class GeneralPage : Page
{
    private readonly SettingsContext _ctx;
    private readonly bool _loading = true;

    public GeneralPage(SettingsContext ctx)
    {
        _ctx = ctx;
        InitializeComponent();
        var g = ctx.Current.General;
        WinKey.IsChecked = g.WinKeyEnabled;
        AltKey.Hotkey = g.AlternateHotkey;
        Startup.IsChecked = g.LaunchAtStartup;
        LanguageBox.SelectedIndex = g.Language switch { L.Spanish => 1, L.English => 2, _ => 0 };
        _loading = false;
    }

    private void WinKey_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        bool v = WinKey.IsChecked == true;
        _ctx.Update(s => s with { General = s.General with { WinKeyEnabled = v } });
    }

    private void Language_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || LanguageBox.SelectedItem is not ComboBoxItem { Tag: string value }) return;
        RestartError.Visibility = Visibility.Collapsed;
        _ctx.Update(s => s with { General = s.General with { Language = value } });
        // Solo se avisa si el idioma efectivo cambia respecto del que está en uso.
        bool restart = L.Resolve(value, System.Globalization.CultureInfo.CurrentUICulture) != L.Current;
        RestartHost.Visibility = restart ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Restart_Click(object sender, RoutedEventArgs e)
    {
        if (!new AppRestart().RestartNow()) RestartError.Visibility = Visibility.Visible;
    }

    private void Startup_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        bool v = Startup.IsChecked == true;
        _ctx.Update(s => s with { General = s.General with { LaunchAtStartup = v } });
    }

    private void AltKey_Validating(object? sender, HotkeyValidatingEventArgs e)
    {
        var windows = _ctx.Current.Windows.Hotkeys;
        foreach (var (id, hk) in windows)
            if (string.Equals(hk, e.Value, StringComparison.OrdinalIgnoreCase))
            {
                e.Error = L.T("Ya lo usa un atajo de Ventanas", "Already used by a Windows shortcut");
                return;
            }
    }

    private void AltKey_Committed(object? sender, string? value)
    {
        _ctx.Update(s => s with { General = s.General with { AlternateHotkey = value ?? "" } });
    }
}
