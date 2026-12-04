using ZeroStart.Core.Localization;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Wpf.Ui.Controls;
using ZeroStart.App.Visuals;
using ZeroStart.Core.Settings;
using ZeroStart.Core.Shortcuts;
using ZeroStart.Platform.Windowing;
using Border = System.Windows.Controls.Border;
using TextBlock = System.Windows.Controls.TextBlock;

namespace ZeroStart.App.Onboarding;

/// <summary>
/// Primer arranque. "Empezar" y la X hacen lo mismo: guardan (tecla Win, iniciar con Windows, OnboardingDone) y cierran.
/// Quien la crea la suelta en Closed. Mismo fondo que la configuración (Sólido/Acrílico/Mica) y aparición escalonada de sus elementos.
/// </summary>
public partial class OnboardingWindow : FluentWindow
{
    private const int MaxStaggered = 10;
    private static readonly FontFamily GlyphFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    private readonly SettingsStore _store;
    private bool _committed;

    public OnboardingWindow(SettingsStore store, ShortcutMap shortcuts, AppearanceService appearance)
    {
        _store = store;
        InitializeComponent();
        Icon = AppIcon.Load(32);
        Logo.Source = AppIcon.Load(48);
        WinKey.IsChecked = store.Current.General.WinKeyEnabled;
        Startup.IsChecked = store.Current.General.LaunchAtStartup;
        BuildChips(shortcuts);
        string alt = store.Current.General.AlternateHotkey;
        if (string.IsNullOrWhiteSpace(alt)) AltHint.Visibility = Visibility.Collapsed;
        else AltHint.Text = L.T($"También podés abrirlo con {alt}.", $"You can also open it with {alt}.");
        nint hwnd = new WindowInteropHelper(this).EnsureHandle();
        WindowCentering.CenterOnCursorMonitor(hwnd, Width, Height);
        WindowAppearance.Attach(this, BackdropTint, appearance);
        // Logo, títulos, cards y chips (los marcados con Motion.Stagger) entran escalonados; sin animaciones, Motion no hace nada.
        Loaded += (_, _) =>
        {
            if (!Motion.ShouldAnimate) return;
            UpdateLayout();
            Motion.RevealStaggered(this, MaxStaggered);
        };
    }

    /// <summary>Chips informativos (mismo estilo que los del Inicio de la launcher) con el prefijo efectivo de cada búsqueda.</summary>
    private void BuildChips(ShortcutMap shortcuts)
    {
        (string Id, string Name, string Glyph)[] defs =
        [
            (ShortcutIds.PrefixFiles, L.T("Archivos", "Files"), ""),
            (ShortcutIds.PrefixCalculator, L.T("Calcular", "Calculate"), ""),
            (ShortcutIds.PrefixClipboard, L.T("Portapapeles", "Clipboard"), ""),
            (ShortcutIds.PrefixCommands, L.T("Comandos", "Commands"), ""),
        ];
        foreach (var (id, name, glyph) in defs)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(9, 0, 9, 0), VerticalAlignment = VerticalAlignment.Center };
            row.Children.Add(Text(glyph, 12, secondary: true, GlyphFont));
            var label = Text(name, 12, secondary: false, null);
            label.Margin = new Thickness(5, 0, 0, 0);
            row.Children.Add(label);
            var prefix = Text(shortcuts.Prefix(id), 11, secondary: true, new FontFamily("Cascadia Mono, Consolas"));
            prefix.Margin = new Thickness(5, 0, 0, 0);
            row.Children.Add(prefix);

            var chip = new Border { Height = 28, CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 6, 4), Child = row };
            chip.SetResourceReference(Border.BorderBrushProperty, "ControlStrokeColorDefaultBrush");
            Motion.SetStagger(chip, true);
            Chips.Children.Add(chip);
        }
    }

    private static TextBlock Text(string text, double size, bool secondary, FontFamily? font)
    {
        var t = new TextBlock { Text = text, FontSize = size, VerticalAlignment = VerticalAlignment.Center };
        if (font is not null) t.FontFamily = font;
        t.SetResourceReference(TextBlock.ForegroundProperty, secondary ? "TextFillColorSecondaryBrush" : "TextFillColorPrimaryBrush");
        return t;
    }

    public IntPtr Handle => new WindowInteropHelper(this).Handle;

    private void Start_Click(object sender, RoutedEventArgs e) => Close();

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (_committed) return;
        _committed = true;
        bool win = WinKey.IsChecked == true, startup = Startup.IsChecked == true;
        _store.Update(s => s with { General = s.General with { WinKeyEnabled = win, LaunchAtStartup = startup, OnboardingDone = true } });
    }
}
