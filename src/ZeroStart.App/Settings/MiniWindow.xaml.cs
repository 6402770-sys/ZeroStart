using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace ZeroStart.App.Settings;

/// <summary>Dibujo de una ventana en miniatura (superficie + barras) para los tiles de tema y fondo y la vista previa. Solo rectángulos.</summary>
public partial class MiniWindow : UserControl
{
    public static readonly DependencyProperty SurfaceProperty = DependencyProperty.Register(
        nameof(Surface), typeof(Brush), typeof(MiniWindow), new PropertyMetadata(null, (d, e) => ((MiniWindow)d).SurfaceLayer.Background = (Brush?)e.NewValue));
    public static readonly DependencyProperty BarProperty = DependencyProperty.Register(
        nameof(Bar), typeof(Brush), typeof(MiniWindow), new PropertyMetadata(null, (d, e) => ((MiniWindow)d).ApplyBar((Brush?)e.NewValue)));
    public static readonly DependencyProperty SurfaceOpacityProperty = DependencyProperty.Register(
        nameof(SurfaceOpacity), typeof(double), typeof(MiniWindow), new PropertyMetadata(1.0, (d, e) => ((MiniWindow)d).SurfaceLayer.Opacity = (double)e.NewValue));

    public MiniWindow() => InitializeComponent();

    public Brush? Surface { get => (Brush?)GetValue(SurfaceProperty); set => SetValue(SurfaceProperty, value); }
    public Brush? Bar { get => (Brush?)GetValue(BarProperty); set => SetValue(BarProperty, value); }

    /// <summary>Opacidad de la superficie (las barras siempre opacas): así se nota el escritorio detrás en Acrílico/Mica.</summary>
    public double SurfaceOpacity { get => (double)GetValue(SurfaceOpacityProperty); set => SetValue(SurfaceOpacityProperty, value); }

    private void ApplyBar(Brush? b)
    {
        B1.Background = B2.Background = B3.Background = B4.Background = b;
    }
}
