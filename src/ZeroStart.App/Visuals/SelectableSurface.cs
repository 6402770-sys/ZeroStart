using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace ZeroStart.App.Visuals;

/// <summary>
/// Superficie de un item (fila, tile, tarjeta, chip) que pinta ella misma, en OnRender, el fondo base, el hover y la selección:
/// un solo elemento por item (sin Borders extra, triggers ni Storyboards). El hover y la selección aparecen con un fade
/// (<see cref="Motion"/>) y, si <see cref="Indicator"/>, la selección suma una barra de acento de 3×16 que entra escalando en Y.
/// Los pinceles se leen por clave de recurso (tema vigente) al dibujar.
/// </summary>
public sealed class SelectableSurface : Decorator
{
    private const int SelectMs = 100, HoverMs = 80, BarMs = 120;

    public static readonly DependencyProperty IsSelectedProperty = DependencyProperty.Register(
        nameof(IsSelected), typeof(bool), typeof(SelectableSurface), new PropertyMetadata(false, (d, e) => ((SelectableSurface)d).OnSelectedChanged((bool)e.NewValue)));

    public static readonly DependencyProperty CornerRadiusProperty = DependencyProperty.Register(
        nameof(CornerRadius), typeof(double), typeof(SelectableSurface),
        new FrameworkPropertyMetadata(6.0, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Fondo base (ej. el tinte de una tarjeta de categoría).</summary>
    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(
        nameof(Fill), typeof(Brush), typeof(SelectableSurface),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty IndicatorProperty = DependencyProperty.Register(
        nameof(Indicator), typeof(bool), typeof(SelectableSurface),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Clave del recurso para la selección (default SubtleFillColorSecondaryBrush).</summary>
    public static readonly DependencyProperty SelectedBrushKeyProperty = DependencyProperty.Register(
        nameof(SelectedBrushKey), typeof(string), typeof(SelectableSurface), new PropertyMetadata("SubtleFillColorSecondaryBrush"));

    /// <summary>Clave del recurso para el hover (default SubtleFillColorSecondaryBrush; null = sin hover).</summary>
    public static readonly DependencyProperty HoverBrushKeyProperty = DependencyProperty.Register(
        nameof(HoverBrushKey), typeof(string), typeof(SelectableSurface), new PropertyMetadata("SubtleFillColorSecondaryBrush"));

    /// <summary>Clave de un recurso para un borde de 1 px que aparece con la selección (null = sin borde).</summary>
    public static readonly DependencyProperty SelectedStrokeKeyProperty = DependencyProperty.Register(
        nameof(SelectedStrokeKey), typeof(string), typeof(SelectableSurface), new PropertyMetadata(null));

    private static readonly DependencyProperty SelectionOpacityProperty = DependencyProperty.Register(
        "SelectionOpacity", typeof(double), typeof(SelectableSurface),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly DependencyProperty HoverOpacityProperty = DependencyProperty.Register(
        "HoverOpacity", typeof(double), typeof(SelectableSurface),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly DependencyProperty BarScaleProperty = DependencyProperty.Register(
        "BarScale", typeof(double), typeof(SelectableSurface),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public bool IsSelected { get => (bool)GetValue(IsSelectedProperty); set => SetValue(IsSelectedProperty, value); }
    public double CornerRadius { get => (double)GetValue(CornerRadiusProperty); set => SetValue(CornerRadiusProperty, value); }
    public Brush? Fill { get => (Brush?)GetValue(FillProperty); set => SetValue(FillProperty, value); }
    public bool Indicator { get => (bool)GetValue(IndicatorProperty); set => SetValue(IndicatorProperty, value); }
    public string SelectedBrushKey { get => (string)GetValue(SelectedBrushKeyProperty); set => SetValue(SelectedBrushKeyProperty, value); }
    public string? HoverBrushKey { get => (string?)GetValue(HoverBrushKeyProperty); set => SetValue(HoverBrushKeyProperty, value); }
    public string? SelectedStrokeKey { get => (string?)GetValue(SelectedStrokeKeyProperty); set => SetValue(SelectedStrokeKeyProperty, value); }

    /// <summary>Al seleccionarse, hace scroll del contenedor para que sea visible (tarjetas dentro de un ScrollViewer).</summary>
    public bool BringIntoViewOnSelect { get; set; }

    private void OnSelectedChanged(bool selected)
    {
        if (selected && BringIntoViewOnSelect && IsLoaded) BringIntoView();
        if (!IsLoaded && !IsVisible)
        {
            // Todavía no se dibujó: estado final directo, sin animar ni crear animaciones.
            SetCurrentValue(SelectionOpacityProperty, selected ? 1.0 : 0.0);
            SetCurrentValue(BarScaleProperty, selected ? 1.0 : 0.0);
            return;
        }
        Motion.To(this, SelectionOpacityProperty, selected ? 1 : 0, SelectMs);
        if (Indicator) Motion.To(this, BarScaleProperty, selected ? 1 : 0, BarMs);
    }

    protected override void OnMouseEnter(MouseEventArgs e)
    {
        base.OnMouseEnter(e);
        if (HoverBrushKey is not null) Motion.To(this, HoverOpacityProperty, 1, HoverMs);
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        if (HoverBrushKey is not null) Motion.To(this, HoverOpacityProperty, 0, HoverMs);
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;
        var rect = new Rect(0, 0, w, h);
        double r = CornerRadius;

        // Transparente: el item entero es clickeable aunque no tenga fondo.
        dc.DrawRoundedRectangle(Brushes.Transparent, null, rect, r, r);
        if (Fill is { } fill) dc.DrawRoundedRectangle(fill, null, rect, r, r);

        double hover = (double)GetValue(HoverOpacityProperty);
        double sel = (double)GetValue(SelectionOpacityProperty);
        // El hover se ve solo mientras no esté seleccionado (la selección lo tapa).
        double hoverShown = hover * (1 - sel);
        if (hoverShown > 0.01 && HoverBrushKey is not null && TryFindResource(HoverBrushKey) is Brush hb)
        {
            dc.PushOpacity(hoverShown);
            dc.DrawRoundedRectangle(hb, null, rect, r, r);
            dc.Pop();
        }
        if (sel > 0.01)
        {
            if (TryFindResource(SelectedBrushKey) is Brush sb)
            {
                dc.PushOpacity(sel);
                dc.DrawRoundedRectangle(sb, null, rect, r, r);
                dc.Pop();
            }
            if (SelectedStrokeKey is { } sk && TryFindResource(sk) is Brush stroke)
            {
                dc.PushOpacity(sel);
                var pen = new Pen(stroke, 1);
                var inner = new Rect(0.5, 0.5, Math.Max(0, w - 1), Math.Max(0, h - 1));
                dc.DrawRoundedRectangle(null, pen, inner, r, r);
                dc.Pop();
            }
        }
        double bar = (double)GetValue(BarScaleProperty);
        if (Indicator && bar > 0.01 && TryFindResource("AccentFillColorDefaultBrush") is Brush accent)
        {
            double bh = 16 * Math.Clamp(bar, 0, 1);
            dc.DrawRoundedRectangle(accent, null, new Rect(4, (h - bh) / 2, 3, bh), 1.5, 1.5);
        }
    }
}
