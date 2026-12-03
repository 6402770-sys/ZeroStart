using System.Windows;
using System.Windows.Controls;
using Wpf.Ui.Controls;
using ZeroStart.Core.Settings;
using ZeroStart.Core.Snippets;
using ZeroStart.Core.Web;
using TextBlock = System.Windows.Controls.TextBlock;
using TextBox = Wpf.Ui.Controls.TextBox;

namespace ZeroStart.App.Settings;

/// <summary>Diálogos de alta/edición de snippets y quicklinks (ContentDialog con validación en vivo).</summary>
internal static class EntryDialogs
{
    private static TextBlock Label(string text, double top = 10)
    {
        var t = new TextBlock { Text = text, FontSize = 12, Margin = new Thickness(0, top, 0, 4) };
        t.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");
        return t;
    }

    private static TextBlock Help(string text)
    {
        var t = new TextBlock { Text = text, FontSize = 12, Margin = new Thickness(0, 4, 0, 0), TextWrapping = TextWrapping.Wrap };
        t.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");
        return t;
    }

    private static TextBlock ErrorBlock()
    {
        var t = new TextBlock { FontSize = 12, Margin = new Thickness(0, 8, 0, 0), TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
        t.SetResourceReference(TextBlock.ForegroundProperty, "SystemFillColorCriticalBrush");
        return t;
    }

    /// <summary>Devuelve el snippet confirmado o null si se canceló. <paramref name="original"/> null = alta.</summary>
    public static async Task<Snippet?> EditSnippetAsync(ContentDialogHost host, IReadOnlyList<Snippet> existing, Snippet? original)
    {
        var name = new TextBox { Text = original?.Name ?? "", PlaceholderText = "Ej. Saludo" };
        var keyword = new TextBox { Text = original?.Keyword ?? "", PlaceholderText = "Ej. ;hola", FontFamily = new System.Windows.Media.FontFamily("Cascadia Mono, Consolas") };
        var text = new TextBox
        {
            Text = original?.Text ?? "", AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinLines = 6, MaxLines = 6,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, FontFamily = new System.Windows.Media.FontFamily("Cascadia Mono, Consolas"),
            VerticalContentAlignment = VerticalAlignment.Top,
        };
        var error = ErrorBlock();
        var panel = new StackPanel { Width = 440 };
        panel.Children.Add(Label("Nombre", 0));
        panel.Children.Add(name);
        panel.Children.Add(Label("Palabra clave"));
        panel.Children.Add(keyword);
        panel.Children.Add(Label("Texto"));
        panel.Children.Add(text);
        panel.Children.Add(Help("Variables: {date}, {time}, {clipboard}"));
        panel.Children.Add(error);

        var dlg = new ContentDialog(host)
        {
            Title = original is null ? "Nuevo snippet" : "Editar snippet",
            Content = panel,
            PrimaryButtonText = "Guardar",
            CloseButtonText = "Cancelar",
            DefaultButton = ContentDialogButton.Primary,
        };
        bool touched = original is not null;
        void Check()
        {
            var cand = new Snippet(name.Text.Trim(), keyword.Text, text.Text);
            string? err = SnippetCrud.Validate(existing, cand, original?.Keyword);
            dlg.IsPrimaryButtonEnabled = err is null;
            error.Text = err ?? "";
            error.Visibility = err is not null && touched ? Visibility.Visible : Visibility.Collapsed;
        }
        void OnChanged(object? _, TextChangedEventArgs __) { touched = true; Check(); }
        name.TextChanged += OnChanged;
        keyword.TextChanged += OnChanged;
        text.TextChanged += OnChanged;
        Check();
        dlg.Loaded += (_, _) => name.Focus();

        if (await dlg.ShowAsync() != ContentDialogResult.Primary) return null;
        return new Snippet(name.Text.Trim(), keyword.Text, text.Text);
    }

    public static async Task<Quicklink?> EditQuicklinkAsync(ContentDialogHost host, IReadOnlyList<Quicklink> existing, Quicklink? original)
    {
        var name = new TextBox { Text = original?.Name ?? "", PlaceholderText = "Ej. Wikipedia" };
        var keyword = new TextBox { Text = original?.Keyword ?? "", PlaceholderText = "Ej. wiki", FontFamily = new System.Windows.Media.FontFamily("Cascadia Mono, Consolas") };
        var url = new TextBox { Text = original?.UrlTemplate ?? "", PlaceholderText = "https://es.wikipedia.org/w/index.php?search={query}" };
        var error = ErrorBlock();
        var panel = new StackPanel { Width = 440 };
        panel.Children.Add(Label("Nombre", 0));
        panel.Children.Add(name);
        panel.Children.Add(Label("Palabra clave"));
        panel.Children.Add(keyword);
        panel.Children.Add(Label("URL"));
        panel.Children.Add(url);
        panel.Children.Add(Help("Usá {query} donde va la búsqueda"));
        panel.Children.Add(error);

        var dlg = new ContentDialog(host)
        {
            Title = original is null ? "Nuevo quicklink" : "Editar quicklink",
            Content = panel,
            PrimaryButtonText = "Guardar",
            CloseButtonText = "Cancelar",
            DefaultButton = ContentDialogButton.Primary,
        };
        bool touched = original is not null;
        void Check()
        {
            var cand = new Quicklink(name.Text.Trim(), keyword.Text, url.Text.Trim());
            string? err = QuicklinkCrud.Validate(existing, cand, original?.Keyword);
            dlg.IsPrimaryButtonEnabled = err is null;
            error.Text = err ?? "";
            error.Visibility = err is not null && touched ? Visibility.Visible : Visibility.Collapsed;
        }
        void OnChanged(object? _, TextChangedEventArgs __) { touched = true; Check(); }
        name.TextChanged += OnChanged;
        keyword.TextChanged += OnChanged;
        url.TextChanged += OnChanged;
        Check();
        dlg.Loaded += (_, _) => name.Focus();

        if (await dlg.ShowAsync() != ContentDialogResult.Primary) return null;
        return new Quicklink(name.Text.Trim(), keyword.Text, url.Text.Trim());
    }

    public static async Task<bool> ConfirmAsync(ContentDialogHost host, string title, string message, string primary)
    {
        var dlg = new ContentDialog(host)
        {
            Title = title,
            Content = message,
            PrimaryButtonText = primary,
            CloseButtonText = "Cancelar",
            DefaultButton = ContentDialogButton.Close,
            PrimaryButtonAppearance = ControlAppearance.Danger,
        };
        return await dlg.ShowAsync() == ContentDialogResult.Primary;
    }
}
