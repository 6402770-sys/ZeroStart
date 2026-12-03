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
        nint hwnd = new WindowInteropHelper(this).EnsureHandle();
        WindowCentering.CenterOnCursorMonitor(hwnd, Width, Height);
        Loaded += (_, _) => NavigateTo(_initial);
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
            nameof(ShortcutsPage) => new ShortcutsPage(),
            nameof(AppearancePage) => new AppearancePage(ctx),
            nameof(AboutPage) => new AboutPage(),
            _ => null,
        };
    }
}
