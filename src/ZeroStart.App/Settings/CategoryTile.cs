using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Wpf.Ui.Appearance;
using ZeroStart.App.Visuals;
using ZeroStart.Core.Appearance;

namespace ZeroStart.App.Settings;

/// <summary>
/// Baldosa de 36×36 (radio 8) con un glifo Segoe Fluent de 18 px: fondo = tinte de la paleta de categorías y glifo = su color de
/// texto. <see cref="Category"/> nulo = color de acento del sistema. Se repinta al cambiar el tema (claro/oscuro) mientras está
/// en pantalla; fuera de ella no escucha nada.
/// </summary>
public sealed class CategoryTile : Border
{
    public static readonly DependencyProperty GlyphProperty = DependencyProperty.Register(
        nameof(Glyph), typeof(string), typeof(CategoryTile), new PropertyMetadata("", (d, e) => ((CategoryTile)d)._glyph.Text = (string)e.NewValue));
    public static readonly DependencyProperty CategoryProperty = DependencyProperty.Register(
        nameof(Category), typeof(string), typeof(CategoryTile), new PropertyMetadata(null, (d, _) => ((CategoryTile)d).Refresh()));

    private readonly TextBlock _glyph = new()
    {
        FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
        FontSize = 18,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
    };

    public CategoryTile()
    {
        Width = Height = 36;
        CornerRadius = new CornerRadius(8);
        Child = _glyph;
        Refresh();
        Loaded += (_, _) =>
        {
            Refresh();
            if (AppearanceService.Current is { } a) { a.Changed -= Refresh; a.Changed += Refresh; }
        };
        Unloaded += (_, _) => { if (AppearanceService.Current is { } a) a.Changed -= Refresh; };
    }

    public string Glyph { get => (string)GetValue(GlyphProperty); set => SetValue(GlyphProperty, value); }

    /// <summary>Nombre de categoría de la paleta; nulo = acento del sistema.</summary>
    public string? Category { get => (string?)GetValue(CategoryProperty); set => SetValue(CategoryProperty, value); }

    private void Refresh()
    {
        bool dark = AppearanceService.Current?.IsDark ?? true;
        if (Category is { } cat)
        {
            var set = CategoryBrushes.For(cat, dark);
            Background = set.Tint;
            _glyph.Foreground = set.Foreground;
        }
        else
        {
            var accent = ApplicationAccentColorManager.SystemAccent;
            var tint = new SolidColorBrush(Color.FromArgb((byte)Math.Round(AppearancePreview.AccentTintAlpha(dark) * 255), accent.R, accent.G, accent.B));
            tint.Freeze();
            Background = tint;
            _glyph.SetResourceReference(TextBlock.ForegroundProperty, "AccentTextFillColorPrimaryBrush");
        }
    }
}
