using System.Windows.Threading;
using ZeroStart.App.Settings;
using ZeroStart.Core.Appearance;
using ZeroStart.Core.Settings;

namespace ZeroStart.App.Visuals;

/// <summary>
/// Estado de apariencia de toda la app (fondo, tema, animaciones), reutilizable por la launcher y por la configuración/onboarding (F3b).
/// El modo de render (software u hardware) se fija al arrancar el proceso según el fondo: cambiar entre Sólido y Acrílico/Mica
/// pide reiniciar (<see cref="RestartRequired"/>, <see cref="AppRestart"/>); entre Transparente, Acrílico y Mica el cambio es en caliente.
/// </summary>
public sealed class AppearanceService
{
    private readonly Dispatcher _ui;
    private BackdropKind _setting;
    private int _transparentOpacity;
    private string _theme;

    /// <summary>Instancia de la app (la fija App al arrancar, como IconImageCache.Instance).</summary>
    public static AppearanceService? Current { get; private set; }

    public AppearanceService(GeneralSettings general, bool startedWithHardware, Dispatcher ui)
    {
        _ui = ui;
        StartedWithHardware = startedWithHardware;
        _setting = Backdrop.Parse(general.Backdrop);
        _transparentOpacity = Backdrop.ClampTransparentOpacity(general.TransparentOpacity);
        _theme = general.Theme;
        IsDark = ThemeService.IsDark(_theme);
        Animations = general.Animations;
        Motion.Enabled = Animations;
        Current = this;
    }

    /// <summary>El proceso arrancó con render por hardware (Acrílico/Mica); si no, por software (Sólido).</summary>
    public bool StartedWithHardware { get; }

    /// <summary>Fondo elegido en los settings.</summary>
    public BackdropKind Setting => _setting;

    /// <summary>Opacidad (%) del tinte del fondo Transparente, ya acotada a 0 a 80.</summary>
    public int TransparentOpacity => _transparentOpacity;

    /// <summary>Fondo que se ve ahora (Sólido hasta reiniciar si el proceso arrancó por software).</summary>
    public BackdropKind Effective => Backdrop.Effective(_setting, StartedWithHardware);

    public bool RestartRequired => Backdrop.RestartRequired(_setting, StartedWithHardware);

    public bool IsDark { get; private set; }
    public bool Animations { get; private set; }

    /// <summary>Algo cambió (tema, fondo o animaciones). Siempre en el hilo UI.</summary>
    public event Action? Changed;

    /// <summary>
    /// El acento del tema compartido cambió ("#RRGGBB" o "System" = el de Windows). Si es distinto del vigente, reaplica el tema con él
    /// y avisa por <see cref="Changed"/>. Hilo UI (si no, se reencola).
    /// </summary>
    public static void ApplyAccent(string accent)
    {
        if (Current is not { } me) { ThemeService.SetAccent(accent); return; }
        if (!me._ui.CheckAccess()) { me._ui.BeginInvoke(() => ApplyAccent(accent)); return; }
        if (!ThemeService.SetAccent(accent)) return;
        me.IsDark = ThemeService.Apply(me._theme);
        DesktopBrush.Invalidate(); // el escritorio de las vistas previas se calcula del acento
        me.Changed?.Invoke();
    }

    /// <summary>Se llama en cada guardado de settings (cualquier hilo). Aplica en el hilo UI y avisa si algo cambió.</summary>
    public void Apply(AppSettings s)
    {
        if (!_ui.CheckAccess()) { _ui.BeginInvoke(() => Apply(s)); return; }
        bool changed = false;

        var kind = Backdrop.Parse(s.General.Backdrop);
        if (kind != _setting) { _setting = kind; changed = true; }
        int opacity = Backdrop.ClampTransparentOpacity(s.General.TransparentOpacity);
        if (opacity != _transparentOpacity) { _transparentOpacity = opacity; changed = true; }

        if (s.General.Animations != Animations)
        {
            Animations = s.General.Animations;
            Motion.Enabled = Animations;
            changed = true;
        }
        if (s.General.Theme != _theme)
        {
            _theme = s.General.Theme;
            IsDark = ThemeService.Apply(_theme);
            changed = true;
        }
        if (changed) Changed?.Invoke();
    }
}
