using ZeroStart.Core.Localization;
using System.Windows;
using System.Windows.Controls;
using ZeroStart.Platform.Input;

namespace ZeroStart.App.Settings.Pages;

public partial class GeneralPage : Page
{
    private readonly SettingsContext _ctx;
    private readonly bool _loading = true;
    private readonly bool _canUseElevated;
    private bool _elevatedBusy;
    private bool _elevatedProgrammatic;

    public GeneralPage(SettingsContext ctx)
    {
        _ctx = ctx;
        InitializeComponent();
        var g = ctx.Current.General;
        WinKey.IsChecked = g.WinKeyEnabled;
        _canUseElevated = ElevatedHookInstaller.CanUse();
        ElevatedKey.IsChecked = g.ElevatedHook && _canUseElevated;
        if (!_canUseElevated)
            ElevatedCard.Description = L.T("Necesita una cuenta de administrador.", "Requires an administrator account.");
        Loaded += (_, _) => { _ctx.ElevatedHook.StateChanged += RefreshElevated; RefreshElevated(); };
        Unloaded += (_, _) => _ctx.ElevatedHook.StateChanged -= RefreshElevated;
        AltKey.Hotkey = g.AlternateHotkey;
        Startup.IsChecked = g.LaunchAtStartup;
        LanguageBox.SelectedIndex = g.Language switch { L.Spanish => 1, L.English => 2, _ => 0 };
        _loading = false;
    }

    private void WinKey_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        bool v = WinKey.IsChecked == true;
        _ctx.Update(s => s with { General = s.General with { WinKeyEnabled = v } });
        RefreshElevated();
    }

    /// <summary>Habilitado según CanUse y la tecla Windows; la línea de estado (Activo / otra versión) según la conexión.</summary>
    private void RefreshElevated()
    {
        var g = _ctx.Current.General;
        ElevatedKey.IsEnabled = _canUseElevated && g.WinKeyEnabled && !_elevatedBusy;
        var svc = _ctx.ElevatedHook;
        string? state = !_canUseElevated || !g.ElevatedHook || !g.WinKeyEnabled ? null
            : svc.VersionMismatch ? L.T("Ayudante de otra versión: apagá y prendé la opción para actualizarlo.", "Helper from another version: turn the option off and on to update it.")
            : svc.Connected ? L.T("Activo", "Active")
            : null;
        ElevatedState.Text = state ?? "";
        ElevatedState.Visibility = state is null ? Visibility.Collapsed : Visibility.Visible;
    }

    private void SetElevatedToggle(bool value)
    {
        _elevatedProgrammatic = true;
        try { ElevatedKey.IsChecked = value; }
        finally { _elevatedProgrammatic = false; }
    }

    private void ShowElevatedError(string text)
    {
        ElevatedError.Text = text;
        ElevatedError.Visibility = Visibility.Visible;
    }

    private async void Elevated_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading || _elevatedBusy || _elevatedProgrammatic) return;
        bool on = ElevatedKey.IsChecked == true;
        ElevatedError.Visibility = Visibility.Collapsed;
        _elevatedBusy = true;
        RefreshElevated(); // deshabilita el interruptor mientras espera el permiso (la espera ocurre fuera del hilo UI)
        try
        {
            if (on)
            {
                var r = await ElevatedHookInstaller.RequestInstallAsync();
                switch (r.Outcome)
                {
                    case HelperOutcome.Ok:
                        _ctx.Update(s => s with { General = s.General with { ElevatedHook = true } }); // el servicio conecta y arranca el ayudante
                        break;
                    case HelperOutcome.Cancelled:
                        SetElevatedToggle(false);
                        ShowElevatedError(L.T("Se canceló el permiso de administrador.", "Administrator permission was cancelled."));
                        break;
                    default:
                        SetElevatedToggle(false);
                        ShowElevatedError(L.T($"No se pudo instalar el ayudante (código {r.Code}).", $"Could not install the helper (code {r.Code})."));
                        break;
                }
            }
            else
            {
                _ctx.Update(s => s with { General = s.General with { ElevatedHook = false } }); // cierra la conexión: el ayudante sale
                var r = await ElevatedHookInstaller.RequestUninstallAsync();
                if (r.Outcome == HelperOutcome.Cancelled)
                    ShowElevatedError(L.T("El ayudante sigue instalado (se canceló el permiso).", "The helper is still installed (permission was cancelled)."));
                else if (r.Outcome == HelperOutcome.Error)
                    ShowElevatedError(L.T($"No se pudo quitar el ayudante (código {r.Code}).", $"Could not remove the helper (code {r.Code})."));
            }
        }
        finally
        {
            _elevatedBusy = false;
            RefreshElevated();
        }
    }

    private void Language_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || LanguageBox.SelectedItem is not ComboBoxItem { Tag: string value }) return;
        RestartError.Visibility = Visibility.Collapsed;
        _ctx.Update(s => s with { General = s.General with { Language = value } });
        // Solo se avisa si el idioma efectivo cambia respecto del que está en uso.
        bool restart = L.Resolve(value, System.Globalization.CultureInfo.CurrentUICulture) != L.Current;
        RestartHost.Visibility = restart ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Restart_Click(object sender, RoutedEventArgs e)
    {
        if (!new AppRestart().RestartNow()) RestartError.Visibility = Visibility.Visible;
    }

    private void Startup_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        bool v = Startup.IsChecked == true;
        _ctx.Update(s => s with { General = s.General with { LaunchAtStartup = v } });
    }

    private void AltKey_Validating(object? sender, HotkeyValidatingEventArgs e)
    {
        var windows = _ctx.Current.Windows.Hotkeys;
        foreach (var (id, hk) in windows)
            if (string.Equals(hk, e.Value, StringComparison.OrdinalIgnoreCase))
            {
                e.Error = L.T("Ya lo usa un atajo de Ventanas", "Already used by a Windows shortcut");
                return;
            }
    }

    private void AltKey_Committed(object? sender, string? value)
    {
        _ctx.Update(s => s with { General = s.General with { AlternateHotkey = value ?? "" } });
    }
}
