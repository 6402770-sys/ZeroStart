using ZeroStart.Core.Localization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ZeroStart.Core.Settings;

namespace ZeroStart.App.Settings.Pages;

public partial class AppsPage : Page
{
    private const string DragFormat = "zs-app";

    private readonly SettingsContext _ctx;
    private readonly AppsViewModel _vm;
    private Point _dragStart;
    private AppRowVm? _dragRow;
    private int _refreshPending;

    public AppsPage(SettingsContext ctx)
    {
        _ctx = ctx;
        _vm = new AppsViewModel(ctx);
        _vm.Refresh();
        DataContext = _vm;
        InitializeComponent();
        // Solo escucha cambios mientras la página está en pantalla.
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _ctx.Store.Changed += OnSettingsChanged;
        _ctx.Catalog.Changed += OnCatalogChanged;
        _ctx.SelectAppRequested += SelectApp;
        if (_ctx.PendingAppId is { } id) { _ctx.PendingAppId = null; SelectApp(id); }
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        _ctx.Store.Changed -= OnSettingsChanged;
        _ctx.Catalog.Changed -= OnCatalogChanged;
        _ctx.SelectAppRequested -= SelectApp;
    }

    private void OnSettingsChanged(AppSettings _) => ScheduleRefresh();
    private void OnCatalogChanged() => ScheduleRefresh();

    // Puede llegar desde cualquier hilo; varios avisos seguidos se juntan en un solo refresco.
    private void ScheduleRefresh()
    {
        if (Interlocked.Exchange(ref _refreshPending, 1) == 1) return;
        Dispatcher.BeginInvoke(() =>
        {
            Interlocked.Exchange(ref _refreshPending, 0);
            _vm.Refresh();
        });
    }

    private void SelectApp(string appId)
    {
        var row = _vm.SelectApp(appId);
        if (row is null) return;
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () =>
        {
            CategoryList.ScrollIntoView(_vm.SelectedCategory);
            AppList.ScrollIntoView(row);
        });
    }

    // --- Categorías ---------------------------------------------------------------------------------------------

    private void CategoryUp_Click(object sender, RoutedEventArgs e) => _vm.MoveSelectedCategory(-1);
    private void CategoryDown_Click(object sender, RoutedEventArgs e) => _vm.MoveSelectedCategory(1);

    private void CategoryEye_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is CategoryRowVm row) _vm.ToggleHidden(row);
    }

    private static CategoryRowVm? RowOf(object sender) => (sender as FrameworkElement)?.DataContext as CategoryRowVm;

    private void Category_DragOver(object sender, DragEventArgs e)
    {
        bool ok = e.Data.GetDataPresent(DragFormat) && RowOf(sender) is not null;
        e.Effects = ok ? DragDropEffects.Move : DragDropEffects.None;
        if (ok) RowOf(sender)!.IsDropTarget = true;
        e.Handled = true;
    }

    private void Category_DragLeave(object sender, DragEventArgs e)
    {
        if (RowOf(sender) is { } row) row.IsDropTarget = false;
    }

    private void Category_Drop(object sender, DragEventArgs e)
    {
        if (RowOf(sender) is not { } row) return;
        row.IsDropTarget = false;
        if (e.Data.GetData(DragFormat) is string appId) _vm.MoveApp(appId, row.Name);
        e.Handled = true;
    }

    // --- Apps ---------------------------------------------------------------------------------------------------

    private void AppList_PreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        _dragStart = e.GetPosition(null);
        _dragRow = e.OriginalSource is DependencyObject d && FindButton(d) is null
            ? (ItemsControl.ContainerFromElement(AppList, d) as ListBoxItem)?.DataContext as AppRowVm
            : null;
    }

    private void AppList_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _dragRow is null) return;
        var diff = e.GetPosition(null) - _dragStart;
        if (Math.Abs(diff.X) < SystemParameters.MinimumHorizontalDragDistance
            && Math.Abs(diff.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        var row = _dragRow;
        _dragRow = null;
        DragDrop.DoDragDrop(AppList, new DataObject(DragFormat, row.Id), DragDropEffects.Move);
    }

    private static DependencyObject? FindButton(DependencyObject d)
    {
        for (var c = d; c is not null; c = System.Windows.Media.VisualTreeHelper.GetParent(c))
            if (c is Wpf.Ui.Controls.Button or System.Windows.Controls.Primitives.ButtonBase) return c;
        return null;
    }

    private static readonly System.Windows.Media.FontFamily TextFont = new("Segoe UI Variable Text, Segoe UI");
    private static readonly System.Windows.Media.FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    private static MenuItem TextItem(string header) => new() { Header = header, FontFamily = TextFont, FontSize = 14 };

    private static FrameworkElement GlyphIcon(string glyph) => new TextBlock
    {
        Text = glyph, FontFamily = IconFont, FontSize = 14, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center,
    };

    private void More_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement fe || fe.DataContext is not AppRowVm app) return;
        // FontFamily explícita: el menú hereda la del botón "…" (fuente de íconos) y todo el texto sale como cuadraditos.
        var menu = new ContextMenu
        {
            PlacementTarget = fe, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom,
            FontFamily = TextFont, FontSize = 14,
        };
        var move = TextItem(L.T("Mover a", "Move to"));
        foreach (var cat in _vm.Categories)
        {
            var item = TextItem(cat.DisplayName);
            item.Icon = GlyphIcon(cat.Glyph);
            item.IsEnabled = !string.Equals(cat.Name, app.Category, StringComparison.OrdinalIgnoreCase);
            string target = cat.Name;
            item.Click += (_, _) => _vm.MoveApp(app.Id, target);
            move.Items.Add(item);
        }
        menu.Items.Add(move);
        if (app.IsMoved)
        {
            var reset = TextItem(L.T("Restablecer categoría", "Reset category"));
            reset.Click += (_, _) => _vm.ResetApp(app.Id);
            menu.Items.Add(reset);
        }
        menu.IsOpen = true;
    }
}
