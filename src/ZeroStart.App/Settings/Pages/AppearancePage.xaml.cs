using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ZeroStart.App.Visuals;
using ZeroStart.Core.Appearance;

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
        switch (Backdrop.Parse(ctx.Current.General.Backdrop))
        {
            case BackdropKind.Transparent: BackdropTransparent.IsChecked = true; break;
            case BackdropKind.Acrylic: BackdropAcrylic.IsChecked = true; break;
            case BackdropKind.Mica: BackdropMica.IsChecked = true; break;
            default: BackdropSolid.IsChecked = true; break;
        }
        OpacitySlider.Value = Backdrop.ClampTransparentOpacity(ctx.Current.General.TransparentOpacity);
        OpacityValue.Text = $"{(int)OpacitySlider.Value} %";
        AnimToggle.IsChecked = ctx.Current.General.Animations;
        RefreshAnimWarning();
        RefreshInfo();
        _loading = false;

        // Mientras la página está en pantalla escucha los cambios de fondo (avisos de GPU y de reinicio); al salir suelta el handler.
        Loaded += (_, _) =>
        {
            RefreshInfo();
            RefreshAnimWarning();
            SystemAnimationState.Changed -= RefreshAnimWarning; SystemAnimationState.Changed += RefreshAnimWarning;
            SystemParameters.StaticPropertyChanged -= SystemParameterChanged; SystemParameters.StaticPropertyChanged += SystemParameterChanged;
            if (AppearanceService.Current is { } a) { a.Changed -= RefreshInfo; a.Changed += RefreshInfo; }
        };
        Unloaded += (_, _) =>
        {
            if (AppearanceService.Current is { } a) a.Changed -= RefreshInfo;
            SystemAnimationState.Changed -= RefreshAnimWarning;
            SystemParameters.StaticPropertyChanged -= SystemParameterChanged;
        };
    }

    /// <summary>
    /// Flechas entre los tiles de un grupo (con cierre cíclico): mueve el foco y selecciona. Se resuelve acá porque el ScrollViewer de
    /// la página se queda con las flechas antes de que la navegación de foco de WPF las vea.
    /// </summary>
    private void Tiles_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        int step = e.Key switch { Key.Right or Key.Down => 1, Key.Left or Key.Up => -1, _ => 0 };
        if (step == 0 || sender is not Panel panel || Keyboard.FocusedElement is not RadioButton current) return;
        var tiles = panel.Children.OfType<RadioButton>().ToList();
        int i = tiles.IndexOf(current);
        if (i < 0) return;
        var next = tiles[(i + step + tiles.Count) % tiles.Count];
        next.Focus();
        next.IsChecked = true;
        e.Handled = true;
    }

    private void Theme_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        string v = ThemeLight.IsChecked == true ? "Light" : ThemeDark.IsChecked == true ? "Dark" : "System";
        _ctx.Update(s => s with { General = s.General with { Theme = v } });
    }

    private void Backdrop_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        var kind = BackdropTransparent.IsChecked == true ? BackdropKind.Transparent : BackdropAcrylic.IsChecked == true ? BackdropKind.Acrylic : BackdropMica.IsChecked == true ? BackdropKind.Mica : BackdropKind.Solid;
        string v = Backdrop.ToSetting(kind);
        RestartError.Visibility = Visibility.Collapsed;
        _ctx.Update(s => s with { General = s.General with { Backdrop = v } });
        RefreshInfo();
    }

    private void Opacity_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (OpacityValue is null) return; // durante InitializeComponent
        int v = Backdrop.ClampTransparentOpacity((int)Math.Round(e.NewValue));
        OpacityValue.Text = $"{v} %";
        if (_loading) return;
        _ctx.Update(s => s with { General = s.General with { TransparentOpacity = v } });
    }

    private void Anim_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        bool on = AnimToggle.IsChecked == true;
        _ctx.Update(s => s with { General = s.General with { Animations = on } });
    }

    /// <summary>Aviso informativo si el fondo elegido usa la GPU; advertencia con "Reiniciar ahora" si el cambio necesita reiniciar.</summary>
    private void RefreshInfo()
    {
        var a = AppearanceService.Current;
        var setting = a?.Setting ?? Backdrop.Parse(_ctx.Current.General.Backdrop);
        GpuInfo.IsOpen = Backdrop.NeedsHardware(setting);
        OpacityCard.Visibility = setting == BackdropKind.Transparent ? Visibility.Visible : Visibility.Collapsed;
        bool restart = a?.RestartRequired ?? false;
        RestartHost.Visibility = restart ? Visibility.Visible : Visibility.Collapsed;
        if (!restart) RestartError.Visibility = Visibility.Collapsed;
    }

    private void SystemParameterChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SystemParameters.ClientAreaAnimation) or null or "") Dispatcher.BeginInvoke(RefreshAnimWarning);
    }

    /// <summary>Muestra el aviso grande solo si Windows tiene las animaciones apagadas; al volver a encenderse desaparece solo.</summary>
    private void RefreshAnimWarning()
    {
        bool off = !SystemAnimationState.Enabled;
        AnimWarning.Visibility = off ? Visibility.Visible : Visibility.Collapsed;
        if (!off) AnimError.Visibility = Visibility.Collapsed;
    }

    private void EnableAnim_Click(object sender, RoutedEventArgs e)
    {
        bool ok = SystemAnimationState.Source.TryEnable();
        RefreshAnimWarning();
        if (!ok) AnimError.Visibility = Visibility.Visible;
    }

    private void OpenVisualEffects_Click(object sender, RoutedEventArgs e)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-settings:easeofaccess-visualeffects") { UseShellExecute = true })?.Dispose(); }
        catch { AnimError.Visibility = Visibility.Visible; }
    }

    private void Restart_Click(object sender, RoutedEventArgs e)
    {
        if (!new AppRestart().RestartNow()) RestartError.Visibility = Visibility.Visible; // AppRestart no guarda estado
    }
}
