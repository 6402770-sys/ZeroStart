using ZeroStart.Core.Localization;
using System.Windows;
using System.Windows.Controls;
using Wpf.Ui.Controls;
using ZeroStart.Core.Settings;
using ZeroStart.Core.Snippets;

namespace ZeroStart.App.Settings.Pages;

public partial class SnippetsPage : Page
{
    private sealed record Row(Snippet Snippet)
    {
        public string Name => Snippet.Name;
        public string Keyword => Snippet.Keyword;
        public string FirstLine
        {
            get
            {
                string t = Snippet.Text ?? "";
                int i = t.IndexOfAny(['\r', '\n']);
                return i < 0 ? t : t[..i];
            }
        }
    }

    private readonly SettingsContext _ctx;
    private readonly ContentDialogHost _host;
    private readonly bool _loading = true;

    public SnippetsPage(SettingsContext ctx, ContentDialogHost host)
    {
        _ctx = ctx;
        _host = host;
        InitializeComponent();
        SettingsUi.ForwardWheel(List);
        AutoExpand.IsChecked = ctx.Current.SnippetOptions.AutoExpand;
        Excluded.SetItems(ctx.Current.SnippetOptions.ExcludedApps);
        Excluded.ItemsChanged += items => _ctx.Update(s => s with { SnippetOptions = s.SnippetOptions with { ExcludedApps = items } });
        Reload();
        _loading = false;
    }

    private void Reload()
    {
        var snippets = _ctx.Current.Snippets;
        List.ItemsSource = snippets.Select(s => new Row(s)).ToList();
        Empty.Visibility = snippets.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        List.Visibility = snippets.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private void AutoExpand_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        bool v = AutoExpand.IsChecked == true;
        _ctx.Update(s => s with { SnippetOptions = s.SnippetOptions with { AutoExpand = v } });
    }

    private async void Add_Click(object sender, RoutedEventArgs e)
    {
        var added = await EntryDialogs.EditSnippetAsync(_host, _ctx.Current.Snippets, null);
        if (added is null) return;
        _ctx.Update(s => SnippetCrud.Add(s, added).Settings ?? s);
        Reload();
    }

    private async void Edit_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not Row row) return;
        var edited = await EntryDialogs.EditSnippetAsync(_host, _ctx.Current.Snippets, row.Snippet);
        if (edited is null) return;
        _ctx.Update(s => SnippetCrud.Update(s, row.Snippet.Keyword, edited).Settings ?? s);
        Reload();
    }

    private async void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not Row row) return;
        if (!await EntryDialogs.ConfirmAsync(_host, L.T("¿Eliminar el snippet?", "Delete the snippet?"), L.T($"Se va a eliminar «{row.Snippet.Name}».", $"«{row.Snippet.Name}» will be deleted."), L.T("Eliminar", "Delete"))) return;
        _ctx.Update(s => SnippetCrud.Remove(s, row.Snippet.Keyword).Settings ?? s);
        Reload();
    }
}
