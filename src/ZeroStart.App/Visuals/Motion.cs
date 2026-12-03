using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace ZeroStart.App.Visuals;

/// <summary>
/// Única puerta de las animaciones de la interfaz. Si el setting Animations está apagado o Windows desactivó las animaciones
/// (<see cref="SystemParameters.ClientAreaAnimation"/>), no anima: aplica el valor final al instante y no crea ningún
/// objeto de animación. Sin Storyboards (todo con BeginAnimation) y nada corre en reposo: cada animación es finita y solo se
/// dispara con la ventana visible.
/// </summary>
public static class Motion
{
    /// <summary>Setting General.Animations (lo fija <see cref="AppearanceService"/>).</summary>
    public static bool Enabled { get; set; } = true;

    public static bool ShouldAnimate => Enabled && SystemParameters.ClientAreaAnimation;

    public static readonly IEasingFunction EaseOut = Frozen(new CubicEase { EasingMode = EasingMode.EaseOut });
    /// <summary>"Rebote" sutil.</summary>
    public static readonly IEasingFunction Bounce = Frozen(new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.25 });

    private static T Frozen<T>(T f) where T : Freezable { f.Freeze(); return f; }

    public const int StaggerStepMs = 18;
    public const int StaggerMaxElements = 24;

    // --- Apertura -------------------------------------------------------------------------------------------------

    /// <summary>Apertura de la ventana: opacidad 0→1, desplazamiento Y 12→0 y escala 0.985→1 en 180 ms (rebote en el movimiento).</summary>
    public static void Open(UIElement root, ScaleTransform scale, TranslateTransform shift)
    {
        if (!ShouldAnimate)
        {
            root.BeginAnimation(UIElement.OpacityProperty, null);
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            shift.BeginAnimation(TranslateTransform.YProperty, null);
            root.Opacity = 1;
            scale.ScaleX = scale.ScaleY = 1;
            shift.Y = 0;
            return;
        }
        root.BeginAnimation(UIElement.OpacityProperty, Anim(0, 1, 180, EaseOut));
        var s = Anim(0.985, 1, 180, Bounce);
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, s);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, s);
        shift.BeginAnimation(TranslateTransform.YProperty, Anim(12, 0, 180, Bounce));
    }

    // --- Aparición escalonada del Inicio --------------------------------------------------------------------------

    /// <summary>
    /// Marca los elementos (tiles, chips, tarjetas) que aparecen escalonados al mostrar el Inicio. Se anima el elemento
    /// marcado, que no debe usar su RenderTransform para otra cosa (el hover va en un hijo, ver <see cref="HoverScaleProperty"/>).
    /// </summary>
    public static readonly DependencyProperty StaggerProperty = DependencyProperty.RegisterAttached(
        "Stagger", typeof(bool), typeof(Motion), new PropertyMetadata(false));

    public static bool GetStagger(DependencyObject d) => (bool)d.GetValue(StaggerProperty);
    public static void SetStagger(DependencyObject d, bool v) => d.SetValue(StaggerProperty, v);

    /// <summary>
    /// Recorre el árbol visual de <paramref name="host"/> y hace aparecer los elementos marcados con opacidad 0→1 + Y 6→0 en
    /// 140 ms, con 18 ms de retardo entre uno y otro. Anima como máximo 24; el resto queda visible al instante.
    /// Debe llamarse en el mismo ciclo en que se muestra la ventana (antes del primer frame) con el layout ya hecho.
    /// </summary>
    public static void RevealStaggered(DependencyObject host, int maxElements = StaggerMaxElements)
    {
        if (!ShouldAnimate) return;
        int n = 0;
        Walk(host, ref n, maxElements);
    }

    private static void Walk(DependencyObject d, ref int n, int max)
    {
        if (n >= max) return;
        if (d is UIElement { Visibility: not Visibility.Visible }) return; // subárbol oculto (ej. la vista de categoría)
        if (d is UIElement el && GetStagger(d))
        {
            Reveal(el, n++);
            return;
        }
        int count = VisualTreeHelper.GetChildrenCount(d);
        for (int i = 0; i < count; i++)
        {
            Walk(VisualTreeHelper.GetChild(d, i), ref n, max);
            if (n >= max) return;
        }
    }

    private static void Reveal(UIElement el, int index)
    {
        TimeSpan delay = TimeSpan.FromMilliseconds(index * StaggerStepMs);
        var shift = new TranslateTransform(0, 6);
        el.RenderTransform = shift;
        el.Opacity = 0;

        var fade = Anim(0, 1, 140, EaseOut, hold: true);
        fade.BeginTime = delay;
        var move = Anim(6, 0, 140, EaseOut, hold: true);
        move.BeginTime = delay;
        // Al terminar se deja el valor final como valor base y se sueltan las animaciones y la transformación.
        move.Completed += (_, _) =>
        {
            el.BeginAnimation(UIElement.OpacityProperty, null);
            el.Opacity = 1;
            el.ClearValue(UIElement.RenderTransformProperty);
        };
        el.BeginAnimation(UIElement.OpacityProperty, fade);
        shift.BeginAnimation(TranslateTransform.YProperty, move);
    }

    // --- Hover (escala) -------------------------------------------------------------------------------------------

    /// <summary>Hover en tiles y tarjetas: escala 1→1.04 en 100 ms (origen al centro). Se crea la transformación recién en el primer hover.</summary>
    public static readonly DependencyProperty HoverScaleProperty = DependencyProperty.RegisterAttached(
        "HoverScale", typeof(bool), typeof(Motion), new PropertyMetadata(false, OnHoverScaleChanged));

    public static bool GetHoverScale(DependencyObject d) => (bool)d.GetValue(HoverScaleProperty);
    public static void SetHoverScale(DependencyObject d, bool v) => d.SetValue(HoverScaleProperty, v);

    private static readonly DoubleAnimation HoverIn = HoverAnim(1.04);
    private static readonly DoubleAnimation HoverOut = HoverAnim(1);

    private static DoubleAnimation HoverAnim(double to)
    {
        var a = new DoubleAnimation(to, TimeSpan.FromMilliseconds(100)) { EasingFunction = EaseOut, FillBehavior = FillBehavior.HoldEnd };
        a.Freeze();
        return a;
    }

    private static void OnHoverScaleChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not UIElement el) return;
        el.MouseEnter -= HoverEnter;
        el.MouseLeave -= HoverLeave;
        if ((bool)e.NewValue)
        {
            el.MouseEnter += HoverEnter;
            el.MouseLeave += HoverLeave;
        }
    }

    private static void HoverEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!ShouldAnimate || sender is not UIElement el) return;
        var st = ScaleOf(el);
        st.BeginAnimation(ScaleTransform.ScaleXProperty, HoverIn);
        st.BeginAnimation(ScaleTransform.ScaleYProperty, HoverIn);
    }

    private static void HoverLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        // Sin transformación todavía = nunca hubo hover animado: nada que deshacer.
        if (sender is not UIElement { RenderTransform: ScaleTransform st }) return;
        if (!ShouldAnimate)
        {
            st.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            st.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            st.ScaleX = st.ScaleY = 1;
            return;
        }
        st.BeginAnimation(ScaleTransform.ScaleXProperty, HoverOut);
        st.BeginAnimation(ScaleTransform.ScaleYProperty, HoverOut);
    }

    private static ScaleTransform ScaleOf(UIElement el)
    {
        if (el.RenderTransform is ScaleTransform s && !s.IsFrozen) return s;
        s = new ScaleTransform(1, 1);
        el.RenderTransformOrigin = new Point(0.5, 0.5);
        el.RenderTransform = s;
        return s;
    }

    // --- Transiciones ---------------------------------------------------------------------------------------------

    /// <summary>Fade de entrada (opacidad 0→1).</summary>
    public static void Fade(UIElement el, int ms)
    {
        if (!ShouldAnimate) { el.BeginAnimation(UIElement.OpacityProperty, null); el.Opacity = 1; return; }
        el.BeginAnimation(UIElement.OpacityProperty, Anim(0, 1, ms, EaseOut));
    }

    /// <summary>Entrada lateral: X <paramref name="fromX"/>→0 + fade (drill-in desde la derecha: +16; volver, desde la izquierda: -16).</summary>
    public static void SlideIn(UIElement el, double fromX, int ms)
    {
        if (!ShouldAnimate) { el.BeginAnimation(UIElement.OpacityProperty, null); el.Opacity = 1; el.ClearValue(UIElement.RenderTransformProperty); return; }
        var shift = new TranslateTransform(fromX, 0);
        el.RenderTransform = shift;
        var move = Anim(fromX, 0, ms, EaseOut);
        move.Completed += (_, _) => { if (ReferenceEquals(el.RenderTransform, shift)) el.ClearValue(UIElement.RenderTransformProperty); };
        el.BeginAnimation(UIElement.OpacityProperty, Anim(0, 1, ms, EaseOut));
        shift.BeginAnimation(TranslateTransform.XProperty, move);
    }

    /// <summary>Entrada de una página de la configuración: opacidad 0→1 + desplazamiento Y 8→0, 140 ms (EaseOut).</summary>
    public static void PageEnter(UIElement el)
    {
        if (!ShouldAnimate) { el.BeginAnimation(UIElement.OpacityProperty, null); el.Opacity = 1; el.ClearValue(UIElement.RenderTransformProperty); return; }
        var shift = new TranslateTransform(0, 8);
        el.RenderTransform = shift;
        var move = Anim(8, 0, 140, EaseOut);
        move.Completed += (_, _) => { if (ReferenceEquals(el.RenderTransform, shift)) el.ClearValue(UIElement.RenderTransformProperty); };
        el.BeginAnimation(UIElement.OpacityProperty, Anim(0, 1, 140, EaseOut));
        shift.BeginAnimation(TranslateTransform.YProperty, move);
    }

    /// <summary>Panel flotante: escala <paramref name="from"/>→1 + fade (el origen lo define RenderTransformOrigin del elemento).</summary>
    public static void Pop(UIElement el, double from, int ms)
    {
        if (!ShouldAnimate) { el.BeginAnimation(UIElement.OpacityProperty, null); el.Opacity = 1; el.ClearValue(UIElement.RenderTransformProperty); return; }
        var scale = new ScaleTransform(from, from);
        el.RenderTransform = scale;
        var s = Anim(from, 1, ms, EaseOut);
        s.Completed += (_, _) => { if (ReferenceEquals(el.RenderTransform, scale)) el.ClearValue(UIElement.RenderTransformProperty); };
        el.BeginAnimation(UIElement.OpacityProperty, Anim(0, 1, ms, EaseOut));
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, s);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, s);
    }

    /// <summary>Anima una propiedad double de <paramref name="target"/> hacia <paramref name="to"/>; sin animaciones, la fija ya.</summary>
    public static void To(DependencyObject target, DependencyProperty dp, double to, int ms)
    {
        var anim = (IAnimatable)target;
        if (!ShouldAnimate)
        {
            anim.BeginAnimation(dp, null);
            target.SetValue(dp, to);
            return;
        }
        double current = (double)target.GetValue(dp);
        target.SetValue(dp, to);
        anim.BeginAnimation(dp, Anim(current, to, ms, EaseOut));
    }

    private static DoubleAnimation Anim(double from, double to, int ms, IEasingFunction ease, bool hold = false) =>
        new(from, to, TimeSpan.FromMilliseconds(ms))
        {
            EasingFunction = ease,
            FillBehavior = hold ? FillBehavior.HoldEnd : FillBehavior.Stop,
        };
}
