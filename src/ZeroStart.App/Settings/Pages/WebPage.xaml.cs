using ZeroStart.Core.Localization;
using System.Windows;
using System.Windows.Controls;
using Wpf.Ui.Controls;
using ZeroStart.Core.Settings;
using ZeroStart.Core.Web;

namespace ZeroStart.App.Settings.Pages;

public partial class WebPage : Page
{
    private readonly SettingsContext _ctx;
    private readonly ContentDialogHost _host;
    private readonly bool _loading = true;

    public WebPage(SettingsContext ctx, ContentDialogHost host)
    {
        _ctx = ctx;
        _host = host;
        InitializeComponent();
        SettingsUi.ForwardWheel(List);
        var web = ctx.Current.Web;
        Engine.ItemsSource = web.Engines.Select(e => e.Name).ToList();
        Engine.SelectedItem = web.Engines.Select(e => e.Name).FirstOrDefault(n => string.Equals(n, web.DefaultEngine, StringComparison.OrdinalIgnoreCase));
        Reload();
        _loading = false;
    }

    private void Reload()
    {
        var links = _ctx.Current.Quicklinks;
        List.ItemsSource = links;
        Empty.Visibility = links.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        List.Visibility = links.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private void Engine_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || Engine.SelectedItem is not string name) return;
        _ctx.Update(s => s with { Web = s.Web with { DefaultEngine = name } });
    }

    private async void Add_Click(object sender, RoutedEventArgs e)
    {
        var added = await EntryDialogs.EditQuicklinkAsync(_host, _ctx.Current.Quicklinks, null);
        if (added is null) return;
        _ctx.Update(s => QuicklinkCrud.Add(s, added).Settings ?? s);
        Reload();
    }

    private async void Edit_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not Quicklink link) return;
        var edited = await EntryDialogs.EditQuicklinkAsync(_host, _ctx.Current.Quicklinks, link);
        if (edited is null) return;
        _ctx.Update(s => QuicklinkCrud.Update(s, link.Keyword, edited).Settings ?? s);
        Reload();
    }

    private async void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not Quicklink link) return;
        if (!await EntryDialogs.ConfirmAsync(_host, L.T("¿Eliminar el quicklink?", "Delete the quicklink?"), L.T($"Se va a eliminar «{link.Name}».", $"«{link.Name}» will be deleted."), L.T("Eliminar", "Delete"))) return;
        _ctx.Update(s => QuicklinkCrud.Remove(s, link.Keyword).Settings ?? s);
        Reload();
    }
}
