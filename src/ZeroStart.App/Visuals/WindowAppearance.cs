using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Wpf.Ui.Controls;
using ZeroStart.Core.Appearance;
using ZeroStart.Platform.Windowing;

namespace ZeroStart.App.Visuals;

/// <summary>
/// Fondo de las ventanas de configuración y onboarding: sigue <see cref="AppearanceService.Effective"/>. Sólido = opaco (fondo de
/// aplicación del tema, sin capa de tinte); Acrílico/Mica = fondo del sistema (solo si el proceso arrancó con render por hardware)
/// con fondo transparente y la misma capa de tinte de legibilidad que la launcher (superficie del tema con <see cref="Backdrop.TintAlpha"/>).
/// Acrílico ↔ Mica y el cambio de tema se aplican en caliente; el handler se suelta al cerrar la ventana.
/// </summary>
public static class WindowAppearance
{
    /// <summary>Aplica el fondo ahora y lo mantiene al día hasta que la ventana se cierre. <paramref name="tint"/> es la capa del fondo de la ventana.</summary>
    public static void Attach(FluentWindow window, Border tint, AppearanceService appearance)
    {
        void Apply() => ApplyNow(window, tint, appearance);
        Apply();
        window.Loaded += (_, _) => Apply(); // Wpf.Ui aplica su propio fondo al cargar: se reafirma el nuestro después
        appearance.Changed += Apply;
        window.Closed += (_, _) => appearance.Changed -= Apply;
    }

    private static void ApplyNow(FluentWindow window, Border tint, AppearanceService appearance)
    {
        var kind = appearance.Effective;
        // Configuración y onboarding tienen su propio fondo: con Transparente (que sin sombra de legibilidad no es legible en ventanas
        // con tanto texto) se ven como con Acrílico.
        if (kind == BackdropKind.Transparent) kind = BackdropKind.Acrylic;
        bool dark = appearance.IsDark;
        nint hwnd = new WindowInteropHelper(window).Handle;

        if (kind == BackdropKind.Solid)
        {
            window.WindowBackdropType = WindowBackdropType.None;
            if (hwnd != 0) WindowEffects.ApplyBackdrop(hwnd, BackdropKind.Solid, dark);
            window.SetResourceReference(Control.BackgroundProperty, "ApplicationBackgroundBrush");
            tint.Visibility = Visibility.Collapsed;
            return;
        }

        var type = kind == BackdropKind.Mica ? WindowBackdropType.Mica : WindowBackdropType.Acrylic;
        window.WindowBackdropType = type;
        Wpf.Ui.Controls.WindowBackdrop.ApplyBackdrop(window, type);
        if (hwnd != 0)
        {
            WindowEffects.SetDarkMode(hwnd, dark);
            WindowEffects.ApplyBackdrop(hwnd, kind, dark);
            if (HwndSource.FromHwnd(hwnd)?.CompositionTarget is { } target) target.BackgroundColor = Colors.Transparent;
        }
        window.Background = Brushes.Transparent;

        var surface = CategoryPalette.Surface(dark);
        var brush = new SolidColorBrush(Color.FromArgb((byte)Math.Round(Backdrop.TintAlpha(kind) * 255), surface.R, surface.G, surface.B));
        brush.Freeze();
        tint.Background = brush;
        tint.Visibility = Visibility.Visible;
    }

}
