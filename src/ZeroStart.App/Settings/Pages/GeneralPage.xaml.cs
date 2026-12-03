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
        _loading = false;
    }

    private void WinKey_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        bool v = WinKey.IsChecked == true;
        _ctx.Update(s => s with { General = s.General with { WinKeyEnabled = v } });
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
                e.Error = "Ya lo usa un atajo de Ventanas";
                return;
            }
    }

    private void AltKey_Committed(object? sender, string? value)
    {
        _ctx.Update(s => s with { General = s.General with { AlternateHotkey = value ?? "" } });
    }
}
