using System.Globalization;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using ZeroStart.Core.Search;

namespace ZeroStart.App.Icons;

/// <summary>
/// Ícono liviano (FrameworkElement con OnRender): glifo de Segoe Fluent Icons o imagen del caché.
/// Solo carga la imagen cuando el elemento se crea, es decir, cuando la fila/tile está realizada (visible).
/// Tamaño = Width/Height.
/// </summary>
public sealed class IconView : FrameworkElement
{
    private const string Placeholder = "";
    private static readonly Typeface GlyphFace = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    public static readonly DependencyProperty IconProperty = DependencyProperty.Register(
        nameof(Icon), typeof(IconRef), typeof(IconView), new PropertyMetadata(null, (d, _) => ((IconView)d).Refresh()));

    public static readonly DependencyProperty ForegroundProperty = TextElement.ForegroundProperty.AddOwner(
        typeof(IconView), new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.Inherits));

    private ImageSource? _image;
    private string? _glyph = Placeholder;
    private CancellationTokenSource? _cts;

    public IconRef? Icon { get => (IconRef?)GetValue(IconProperty); set => SetValue(IconProperty, value); }
    public Brush Foreground { get => (Brush)GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }

    public IconView()
    {
        IsHitTestVisible = false;
        SnapsToDevicePixels = true;
        Unloaded += (_, _) => { _cts?.Cancel(); _cts = null; };
    }

    private void Refresh()
    {
        _cts?.Cancel();
        _cts = null;
        _image = null;
        var icon = Icon;
        if (icon is null || icon.Kind == IconKind.None || string.IsNullOrEmpty(icon.Value))
        {
            _glyph = Placeholder;
        }
        else if (icon.Kind == IconKind.Glyph)
        {
            _glyph = GlyphText.Resolve(icon.Value);
        }
        else
        {
            _glyph = Placeholder;
            var cache = IconImageCache.Instance;
            if (cache is not null && double.IsFinite(Width) && Width > 0)
            {
                int px = (int)Math.Ceiling(Width * VisualTreeHelper.GetDpi(this).DpiScaleX);
                if (cache.TryGet(icon, px, out var hit)) { if (hit is not null) { _image = hit; _glyph = null; } }
                else _ = LoadAsync(cache, icon, px);
            }
        }
        InvalidateVisual();
    }

    private async Task LoadAsync(IconImageCache cache, IconRef icon, int px)
    {
        var cts = _cts = new CancellationTokenSource();
        try
        {
            var img = await cache.GetAsync(icon, px, cts.Token);
            if (cts.IsCancellationRequested || img is null) return;
            _image = img;
            _glyph = null;
            InvalidateVisual();
        }
        catch (OperationCanceledException) { }
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;
        if (_image is not null)
        {
            dc.DrawImage(_image, new Rect(0, 0, w, h));
            return;
        }
        if (_glyph is null) return;
        var ft = new FormattedText(_glyph, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, GlyphFace,
            h * 0.85, Foreground, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        dc.DrawText(ft, new Point((w - ft.WidthIncludingTrailingWhitespace) / 2, (h - ft.Height) / 2));
    }
}
