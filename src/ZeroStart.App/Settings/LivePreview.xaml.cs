using System.Windows;
using System.Windows.Controls;
using ZeroStart.App.Visuals;
using ZeroStart.Core.Appearance;

namespace ZeroStart.App.Settings;

/// <summary>
/// Vista previa en vivo de la página Apariencia: una mini launcher (XAML liviano, solo glifos y rectángulos) sobre un "escritorio"
/// en gradiente. La superficie usa los pinceles del tema y la opacidad del fondo elegido. Se actualiza al cambiar tema, fondo o
/// animaciones y, con animaciones prendidas, la mini launcher repite su aparición (escala 0.97→1 + fade, 160 ms).
/// Escucha cambios solo mientras está en pantalla.
/// </summary>
public partial class LivePreview : UserControl
{
    public LivePreview()
    {
        InitializeComponent();
        Desktop.Background = DesktopBrush.Instance;
        Refresh();
        Loaded += (_, _) =>
        {
            Refresh();
            if (AppearanceService.Current is { } a) { a.Changed -= OnChanged; a.Changed += OnChanged; }
        };
        Unloaded += (_, _) => { if (AppearanceService.Current is { } a) a.Changed -= OnChanged; };
    }

    private void OnChanged()
    {
        Refresh();
        Motion.Pop(Mini, 0.97, 160);
    }

    private void Refresh()
    {
        var a = AppearanceService.Current;
        bool dark = a?.IsDark ?? true;
        Surface.Opacity = AppearancePreview.SurfaceOpacity(a?.Setting ?? BackdropKind.Solid, a?.TransparentOpacity ?? Backdrop.DefaultTransparentOpacity);

        var dev = CategoryBrushes.For("Desarrollo", dark);
        Card1.Background = dev.Tint;
        Card1Glyph.Foreground = Card1Name.Foreground = dev.Foreground;
        var games = CategoryBrushes.For("Juegos", dark);
        Card2.Background = games.Tint;
        Card2Glyph.Foreground = Card2Name.Foreground = games.Foreground;
    }
}
