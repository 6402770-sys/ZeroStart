using System.Windows;
using System.Windows.Interop;
using Wpf.Ui.Abstractions;
using Wpf.Ui.Controls;
using ZeroStart.App.Settings.Pages;
using ZeroStart.Core.Settings;
using ZeroStart.Platform.Windowing;

namespace ZeroStart.App.Settings;

public partial class SettingsWindow : FluentWindow
{
    private static readonly (SettingsPage Page, Type Type)[] Map =
    [
        (SettingsPage.General, typeof(GeneralPage)), (SettingsPage.Apps, typeof(AppsPage)),
        (SettingsPage.Files, typeof(FilesPage)), (SettingsPage.Clipboard, typeof(ClipboardPage)),
        (SettingsPage.Snippets, typeof(SnippetsPage)), (SettingsPage.Web, typeof(WebPage)),
        (SettingsPage.Windows, typeof(WindowsPage)), (SettingsPage.Shortcuts, typeof(ShortcutsPage)),
        (SettingsPage.Appearance, typeof(AppearancePage)), (SettingsPage.About, typeof(AboutPage)),
    ];

    private readonly SettingsContext _ctx;
    private readonly SettingsPage _initial;

    public SettingsWindow(SettingsContext ctx, SettingsPage initial)
    {
        _ctx = ctx;
        _initial = initial;
        InitializeComponent();
        Icon = AppIcon.Load(32);
        Nav.SetPageProviderService(new PageProvider(ctx, DialogHost));
        // El ScrollViewer externo de WPF-UI es el que scrollea las páginas (con la rueda): sin scroll horizontal, así el
        // contenido se ajusta al ancho en vez de medirse con ancho infinito.
        Nav.Loaded += (_, _) =>
        {
            if (Nav.Template.FindName("PART_NavigationViewContentPresenter", Nav) is DependencyObject p
                && FirstScrollViewer(p) is { } sv)
                sv.HorizontalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Disabled;
        };
        nint hwnd = new WindowInteropHelper(this).EnsureHandle();
        WindowCentering.CenterOnCursorMonitor(hwnd, Width, Height);
        Loaded += (_, _) => NavigateTo(_initial);
    }

    private static System.Windows.Controls.ScrollViewer? FirstScrollViewer(DependencyObject d)
    {
        int n = System.Windows.Media.VisualTreeHelper.GetChildrenCount(d);
        for (int i = 0; i < n; i++)
        {
            var c = System.Windows.Media.VisualTreeHelper.GetChild(d, i);
            if (c is System.Windows.Controls.ScrollViewer sv) return sv;
            if (FirstScrollViewer(c) is { } r) return r;
        }
        return null;
    }

    public IntPtr Handle => new WindowInteropHelper(this).Handle;

    public void NavigateTo(SettingsPage page)
    {
        foreach (var (p, type) in Map)
            if (p == page) { Nav.Navigate(type); return; }
    }

    private sealed class PageProvider(SettingsContext ctx, ContentDialogHost host) : INavigationViewPageProvider
    {
        public object? GetPage(Type pageType) => pageType.Name switch
        {
            nameof(GeneralPage) => new GeneralPage(ctx),
            nameof(AppsPage) => new AppsPage(ctx),
            nameof(FilesPage) => new FilesPage(ctx),
            nameof(ClipboardPage) => new ClipboardPage(ctx, host),
            nameof(SnippetsPage) => new SnippetsPage(ctx, host),
            nameof(WebPage) => new WebPage(ctx, host),
            nameof(WindowsPage) => new WindowsPage(ctx),
            nameof(ShortcutsPage) => new ShortcutsPage(ctx, host),
            nameof(AppearancePage) => new AppearancePage(ctx),
            nameof(AboutPage) => new AboutPage(),
            _ => null,
        };
    }
}
