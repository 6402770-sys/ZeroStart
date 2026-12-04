using ZeroStart.Core.Localization;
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
        var name = new TextBox { Text = original?.Name ?? "", PlaceholderText = L.T("Ej. Saludo", "E.g. Greeting") };
        var keyword = new TextBox { Text = original?.Keyword ?? "", PlaceholderText = L.T("Ej. ;hola", "E.g. ;hello"), FontFamily = new System.Windows.Media.FontFamily("Cascadia Mono, Consolas") };
        var text = new TextBox
        {
            Text = original?.Text ?? "", AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinLines = 6, MaxLines = 6,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, FontFamily = new System.Windows.Media.FontFamily("Cascadia Mono, Consolas"),
            VerticalContentAlignment = VerticalAlignment.Top,
        };
        var error = ErrorBlock();
        var panel = new StackPanel { Width = 440 };
        panel.Children.Add(Label(L.T("Nombre", "Name"), 0));
        panel.Children.Add(name);
        panel.Children.Add(Label(L.T("Palabra clave", "Keyword")));
        panel.Children.Add(keyword);
        panel.Children.Add(Label(L.T("Texto", "Text")));
        panel.Children.Add(text);
        panel.Children.Add(Help("Variables: {date}, {time}, {clipboard}"));
        panel.Children.Add(error);

        var dlg = new ContentDialog(host)
        {
            Title = original is null ? L.T("Nuevo snippet", "New snippet") : L.T("Editar snippet", "Edit snippet"),
            Content = panel,
            PrimaryButtonText = L.T("Guardar", "Save"),
            CloseButtonText = L.T("Cancelar", "Cancel"),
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
        var name = new TextBox { Text = original?.Name ?? "", PlaceholderText = L.T("Ej. Wikipedia", "E.g. Wikipedia") };
        var keyword = new TextBox { Text = original?.Keyword ?? "", PlaceholderText = L.T("Ej. wiki", "E.g. wiki"), FontFamily = new System.Windows.Media.FontFamily("Cascadia Mono, Consolas") };
        var url = new TextBox { Text = original?.UrlTemplate ?? "", PlaceholderText = L.T("https://es.wikipedia.org/w/index.php?search={query}", "https://en.wikipedia.org/w/index.php?search={query}") };
        var error = ErrorBlock();
        var panel = new StackPanel { Width = 440 };
        panel.Children.Add(Label(L.T("Nombre", "Name"), 0));
        panel.Children.Add(name);
        panel.Children.Add(Label(L.T("Palabra clave", "Keyword")));
        panel.Children.Add(keyword);
        panel.Children.Add(Label("URL"));
        panel.Children.Add(url);
        panel.Children.Add(Help(L.T("Usá {query} donde va la búsqueda", "Use {query} where the search goes")));
        panel.Children.Add(error);

        var dlg = new ContentDialog(host)
        {
            Title = original is null ? L.T("Nuevo quicklink", "New quicklink") : L.T("Editar quicklink", "Edit quicklink"),
            Content = panel,
            PrimaryButtonText = L.T("Guardar", "Save"),
            CloseButtonText = L.T("Cancelar", "Cancel"),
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
            CloseButtonText = L.T("Cancelar", "Cancel"),
            DefaultButton = ContentDialogButton.Close,
            PrimaryButtonAppearance = ControlAppearance.Danger,
        };
        return await dlg.ShowAsync() == ContentDialogResult.Primary;
    }
}
