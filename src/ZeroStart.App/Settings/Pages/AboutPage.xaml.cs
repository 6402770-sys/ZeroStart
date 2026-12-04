using ZeroStart.Core.Localization;
using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using ZeroStart.Core;

namespace ZeroStart.App.Settings.Pages;

public partial class AboutPage : Page
{
    public AboutPage()
    {
        InitializeComponent();
        var v = Assembly.GetExecutingAssembly().GetName().Version;
        VersionText.Text = L.T("Versión ", "Version ") + (v is null ? "?" : $"{v.Major}.{v.Minor}.{v.Build}");
        DataCard.Description = AppPaths.Root;
    }

    private void OpenData_Click(object sender, RoutedEventArgs e)
    {
        AppPaths.EnsureCreated();
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{AppPaths.Root}\"") { UseShellExecute = false })?.Dispose();
    }
}
