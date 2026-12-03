using System.Windows;
using System.Windows.Controls;
using Wpf.Ui.Controls;
using TextBlock = System.Windows.Controls.TextBlock;

namespace ZeroStart.App.Settings;

/// <summary>CardControl con título de 14 px y descripción de 12 px en color secundario como Header; el control va a la derecha.</summary>
public class SettingCard : CardControl
{
    public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(
        nameof(Title), typeof(string), typeof(SettingCard), new PropertyMetadata("", (d, _) => ((SettingCard)d).Sync()));
    public static readonly DependencyProperty DescriptionProperty = DependencyProperty.Register(
        nameof(Description), typeof(string), typeof(SettingCard), new PropertyMetadata("", (d, _) => ((SettingCard)d).Sync()));

    private readonly TextBlock _title = new() { FontSize = 14, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _desc = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed, Margin = new Thickness(0, 2, 0, 0) };

    public SettingCard()
    {
        SetResourceReference(StyleProperty, typeof(CardControl)); // el estilo implícito de Wpf.Ui es por tipo exacto
        Margin = new Thickness(0, 0, 0, 4);
        _title.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorPrimaryBrush");
        _desc.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");
        var panel = new StackPanel();
        panel.Children.Add(_title);
        panel.Children.Add(_desc);
        Header = panel;
    }

    public string Title { get => (string)GetValue(TitleProperty); set => SetValue(TitleProperty, value); }
    public string Description { get => (string)GetValue(DescriptionProperty); set => SetValue(DescriptionProperty, value); }

    private void Sync()
    {
        _title.Text = Title;
        _desc.Text = Description;
        _desc.Visibility = string.IsNullOrEmpty(Description) ? Visibility.Collapsed : Visibility.Visible;
    }
}
