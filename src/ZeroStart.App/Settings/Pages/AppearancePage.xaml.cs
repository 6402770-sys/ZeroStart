using System.Windows;
using System.Windows.Controls;

namespace ZeroStart.App.Settings.Pages;

public partial class AppearancePage : Page
{
    private readonly SettingsContext _ctx;
    private readonly bool _loading = true;

    public AppearancePage(SettingsContext ctx)
    {
        _ctx = ctx;
        InitializeComponent();
        switch (ctx.Current.General.Theme)
        {
            case "Light": ThemeLight.IsChecked = true; break;
            case "Dark": ThemeDark.IsChecked = true; break;
            default: ThemeSystem.IsChecked = true; break;
        }
        _loading = false;
    }

    private void Theme_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        string v = ThemeLight.IsChecked == true ? "Light" : ThemeDark.IsChecked == true ? "Dark" : "System";
        _ctx.Update(s => s with { General = s.General with { Theme = v } });
    }
}
