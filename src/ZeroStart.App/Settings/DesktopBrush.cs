using System.Windows;
using System.Windows.Media;
using Wpf.Ui.Appearance;
using ZeroStart.Core.Appearance;

namespace ZeroStart.App.Settings;

/// <summary>Gradiente del "escritorio" simulado de la vista previa y de los tiles de fondo (derivado del acento del sistema).</summary>
public static class DesktopBrush
{
    private static Brush? _instance;

    /// <summary>Pincel congelado compartido: diagonal, acento oscurecido → acento aclarado.</summary>
    public static Brush Instance => _instance ??= Create();

    /// <summary>El acento cambió: el próximo <see cref="Instance"/> se recalcula.</summary>
    public static void Invalidate() => _instance = null;

    private static Brush Create()
    {
        var a = ApplicationAccentColorManager.SystemAccent;
        var (start, end) = AppearancePreview.DesktopGradient(new Rgb(a.R, a.G, a.B));
        var brush = new LinearGradientBrush(
            Color.FromRgb(start.R, start.G, start.B), Color.FromRgb(end.R, end.G, end.B), new Point(0, 0), new Point(1, 1));
        brush.Freeze();
        return brush;
    }
}
