using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using ZeroStart.Platform.Windowing;

namespace ZeroStart.App;

public partial class LauncherWindow : Window
{
    private const double BottomMarginDip = 12;
    private nint _hwnd;
    private long _lastAutoHideTicks;

    public LauncherWindow()
    {
        InitializeComponent();
        // El HWND se crea una sola vez, sin mostrar la ventana.
        _hwnd = new WindowInteropHelper(this).EnsureHandle();
        if (HwndSource.FromHwnd(_hwnd)?.CompositionTarget is { } target)
            target.BackgroundColor = Colors.Transparent;
        WindowEffects.ApplyDarkMicaRounded(_hwnd);

        Deactivated += (_, _) => { _lastAutoHideTicks = Environment.TickCount64; Hide(); };
        PreviewKeyDown += OnPreviewKeyDown;
    }

    public void Toggle()
    {
        if (IsVisible) Hide();
        // Un clic en el tray desactiva la ventana (se oculta) y después llama a Toggle: no reabrir.
        else if (Environment.TickCount64 - _lastAutoHideTicks > 300) ShowLauncher();
    }

    /// <summary>Solo muestra (no alterna): lo usa la segunda instancia vía pipe.</summary>
    public void ShowFromPipe()
    {
        if (IsVisible) ForegroundWindow.ForceForeground(_hwnd);
        else ShowLauncher();
    }

    private void ShowLauncher()
    {
        WindowPlacement.PlaceBottomCenterOnCursorMonitor(_hwnd, Width, Height, BottomMarginDip);
        Show();
        ForegroundWindow.ForceForeground(_hwnd);
        Activate();
        SearchBox.Focus();
        SearchBox.SelectAll();
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Hide();
            e.Handled = true;
        }
    }
}
