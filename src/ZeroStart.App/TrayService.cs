using ZeroStart.Core.Localization;
using System.Windows;
using System.Windows.Controls;
using Wpf.Ui.Tray.Controls;
using ZeroStart.Core.Settings;

namespace ZeroStart.App;

public sealed class TrayService : IDisposable
{
    private readonly NotifyIcon _icon;

    public TrayService(LauncherWindow launcher, ISettingsLauncher settingsLauncher)
    {
        var menu = new ContextMenu();
        var show = new MenuItem { Header = L.T("Mostrar", "Show") };
        show.Click += (_, _) => launcher.Toggle();
        var settings = new MenuItem { Header = L.T("Configuración", "Settings") };
        settings.Click += (_, _) => settingsLauncher.Open();
        var exit = new MenuItem { Header = L.T("Salir", "Exit") };
        exit.Click += (_, _) => Application.Current.Shutdown();
        menu.Items.Add(show);
        menu.Items.Add(settings);
        menu.Items.Add(new Separator());
        menu.Items.Add(exit);

        _icon = new NotifyIcon
        {
            TooltipText = "ZeroStart",
            Icon = AppIcon.Load(32),
            Menu = menu,
            FocusOnLeftClick = false,
            MenuOnRightClick = true,
        };
#pragma warning disable CS8622 // nulabilidad del delegado RoutedNotifyIconEvent de WPF-UI
        _icon.LeftClick += (NotifyIcon sender, RoutedEventArgs e) => launcher.Toggle();
#pragma warning restore CS8622
        _icon.Register();
    }

    public void Dispose() => _icon.Unregister();
}
