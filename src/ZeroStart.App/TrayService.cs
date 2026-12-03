using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Wpf.Ui.Tray.Controls;
using ZeroStart.Core.Settings;

namespace ZeroStart.App;

public sealed class TrayService : IDisposable
{
    private readonly NotifyIcon _icon;

    public TrayService(LauncherWindow launcher, ISettingsLauncher settingsLauncher)
    {
        var menu = new ContextMenu();
        var show = new MenuItem { Header = "Mostrar" };
        show.Click += (_, _) => launcher.Toggle();
        var settings = new MenuItem { Header = "Configuración" };
        settings.Click += (_, _) => settingsLauncher.Open();
        var exit = new MenuItem { Header = "Salir" };
        exit.Click += (_, _) => Application.Current.Shutdown();
        menu.Items.Add(show);
        menu.Items.Add(settings);
        menu.Items.Add(new Separator());
        menu.Items.Add(exit);

        _icon = new NotifyIcon
        {
            TooltipText = "ZeroStart",
            Icon = CreateIcon(),
            Menu = menu,
            FocusOnLeftClick = false,
            MenuOnRightClick = true,
        };
#pragma warning disable CS8622 // nulabilidad del delegado RoutedNotifyIconEvent de WPF-UI
        _icon.LeftClick += (NotifyIcon sender, RoutedEventArgs e) => launcher.Toggle();
#pragma warning restore CS8622
        _icon.Register();
    }

    private static ImageSource CreateIcon()
    {
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(0x4C, 0x7D, 0xFF)), null, new Rect(0, 0, 32, 32), 8, 8);
            var text = new FormattedText("Z", System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface("Segoe UI Semibold"), 22, Brushes.White, 1.0);
            dc.DrawText(text, new Point((32 - text.Width) / 2, (32 - text.Height) / 2));
        }
        var bmp = new RenderTargetBitmap(32, 32, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(dv);
        bmp.Freeze();
        return bmp;
    }

    public void Dispose() => _icon.Unregister();
}
