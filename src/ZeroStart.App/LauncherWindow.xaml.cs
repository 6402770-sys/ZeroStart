using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using ZeroStart.App.Settings;
using ZeroStart.App.ViewModels;
using ZeroStart.App.Visuals;
using ZeroStart.Core.Appearance;
using ZeroStart.Core.Search;
using ZeroStart.Core.Shortcuts;
using ZeroStart.Core.Windowing;
using ZeroStart.Platform.Shell;
using ZeroStart.Platform.Windowing;

namespace ZeroStart.App;

public partial class LauncherWindow : Window
{
    private const double BottomMarginDip = 12;
    private const string PinFormat = "zs-pin";

    private static readonly DropShadowEffect PanelShadow = FrozenShadow();
    // Sombra de legibilidad del fondo Transparente: una sola, sobre todo el contenido (Root); negra en oscuro, blanca en claro.
    private static readonly DropShadowEffect ReadabilityShadowDark = FrozenReadabilityShadow(Colors.Black);
    private static readonly DropShadowEffect ReadabilityShadowLight = FrozenReadabilityShadow(Colors.White);

    private readonly LauncherViewModel _vm;
    private readonly AppearanceService _appearance;
    private readonly PreviousWindowTracker _previous;
    private int _previewVersion;
    private nint _hwnd;
    private long _lastAutoHideTicks;
    private AnchorEdge? _lastAnchorEdge; // último borde recibido por toggle-at; solo en memoria
    private Point _dragOrigin;
    private TileVm? _dragCandidate;
    private bool _dragged;
    private Point _lastMouse;
    private bool _wasSubView;
    private bool _menuOpen;

    private static DropShadowEffect FrozenReadabilityShadow(Color color)
    {
        var e = new DropShadowEffect { Color = color, BlurRadius = 4, ShadowDepth = 1, Direction = 270, Opacity = 0.6 };
        e.Freeze();
        return e;
    }

    private static DropShadowEffect FrozenShadow()
    {
        var e = new DropShadowEffect { Color = Colors.Black, BlurRadius = 18, ShadowDepth = 3, Direction = 270, Opacity = 0.35 };
        e.Freeze();
        return e;
    }

    public LauncherWindow(LauncherViewModel vm, PreviousWindowTracker previous, AppearanceService appearance)
    {
        _vm = vm;
        _previous = previous;
        _appearance = appearance;
        DataContext = vm;
        InitializeComponent();
        // El HWND se crea una sola vez, sin mostrar la ventana.
        _hwnd = new WindowInteropHelper(this).EnsureHandle();
        if (HwndSource.FromHwnd(_hwnd)?.CompositionTarget is { } target)
            target.BackgroundColor = Colors.Transparent;
        ApplyAppearance();
        appearance.Changed += ApplyAppearance;

        // Con el menú real de Windows abierto (la launcher es su dueña) no se oculta sola.
        Deactivated += (_, _) => { if (_menuOpen) return; _lastAutoHideTicks = Environment.TickCount64; Hide(); };
        IsVisibleChanged += (_, e) => { if (e.NewValue is false) { vm.OnHidden(); ClearPreview(); } };
        PreviewKeyDown += OnPreviewKeyDown;
        vm.HideRequested += Hide;
        vm.FocusSearchRequested += () => SearchBox.Focus();
        vm.ShellMenuHandler = ShowShellMenuAsync;
        vm.PanelSelectionChanged += OnPanelSelectionChanged;
        vm.CaretToEndRequested += () => SearchBox.CaretIndex = SearchBox.Text.Length; // el texto cambió por código (exploración)
        vm.PropertyChanged += OnVmPropertyChanged;
    }

    /// <summary>
    /// Fondo del sistema (Transparente/Acrílico/Mica/Sólido), modo oscuro/claro de DWM y capa de tinte de legibilidad. Se llama al crear la
    /// ventana y en cada cambio de tema o fondo (entre Transparente, Acrílico y Mica es en caliente; con Sólido el render por software impide el fondo del sistema).
    /// </summary>
    private void ApplyAppearance()
    {
        var kind = _appearance.Effective;
        bool dark = _appearance.IsDark;
        WindowEffects.ApplyBackdrop(_hwnd, kind, dark);

        ApplyTint();

        // La sombra del panel solo con render por hardware (en Sólido, sin sombra); en Transparente tampoco: ensuciaría lo que se ve a través.
        PanelCard.Effect = kind is BackdropKind.Solid or BackdropKind.Transparent ? null : PanelShadow;
        // Sombra de legibilidad: solo en Transparente, un único efecto sobre el contenido (Root, por encima de BackdropTint).
        Root.Effect = kind == BackdropKind.Transparent ? (dark ? ReadabilityShadowDark : ReadabilityShadowLight) : null;
    }

    /// <summary>Capa de tinte de legibilidad (superficie del tema con la opacidad del fondo; en Transparente, la elegida o 1 si Windows apagó la transparencia).</summary>
    private void ApplyTint()
    {
        var kind = _appearance.Effective;
        var surface = CategoryPalette.Surface(_appearance.IsDark);
        bool winTransparency = kind != BackdropKind.Transparent || ThemeService.WindowsTransparencyEnabled();
        var tint = new SolidColorBrush(Color.FromArgb((byte)Math.Round(Backdrop.TintAlpha(kind, _appearance.TransparentOpacity, winTransparency) * 255), surface.R, surface.G, surface.B));
        tint.Freeze();
        BackdropTint.Background = tint;
    }

    // Pedidos de mostrar sin ancla propia (tecla Win, atajo, pipe "show"): antes de mostrar se le pregunta a ZeroBar dónde está el botón
    // Zero (ZeroBarClient, ≤ 50 ms, fuera del hilo de UI). Todo corre en el hilo de UI; _showVersion sube con cada pedido nuevo, con cada
    // cancelación y con cada ShowLauncher, así que una consulta que vuelve tarde y ya no es la última no muestra nada.
    private int _showVersion;
    private bool _showPending; // hay una consulta en curso: la ventana todavía no es visible

    public void Toggle()
    {
        // Otra orden de alternar con la consulta en curso (otro toque de Win): el segundo toque cancela la apertura pendiente.
        if (_showPending) CancelPendingShow();
        else if (IsVisible) Hide();
        // Un clic en el tray desactiva la ventana (se oculta) y después llama a Toggle: no reabrir.
        else if (Environment.TickCount64 - _lastAutoHideTicks > 300) { PerfLog.MarkShowRequest(); ShowResolvingAnchor(); }
    }

    /// <summary>Solo muestra (no alterna): lo usa la segunda instancia vía pipe.</summary>
    public void ShowFromPipe()
    {
        if (IsVisible) ForegroundWindow.ForceForeground(_hwnd);
        else if (!_showPending) ShowResolvingAnchor(); // con una consulta en curso, esa misma ya va a mostrar
    }

    /// <summary>Alterna anclada a (x, y) en píxeles físicos (botón Zero de ZeroBar); mismo guard de auto-ocultado que <see cref="Toggle"/>.</summary>
    public void ToggleAt(AnchorEdge edge, int x, int y)
    {
        if (_showPending) CancelPendingShow();
        else if (IsVisible) Hide();
        else if (Environment.TickCount64 - _lastAutoHideTicks > 300)
        {
            PerfLog.MarkShowRequest();
            ShowAnchored(edge, x, y);
        }
    }

    private void ShowAnchored(AnchorEdge edge, int x, int y)
    {
        _lastAnchorEdge = edge;
        ShowLauncher(() => WindowPlacement.PlaceAnchored(_hwnd, Width, Height, edge, x, y, BottomMarginDip), edge == AnchorEdge.Top);
    }

    private void CancelPendingShow()
    {
        _showVersion++;
        _showPending = false;
    }

    /// <summary>
    /// Muestra anclada al botón Zero si ZeroBar corre y contesta a tiempo; si no, con la posición por defecto de siempre. Sin ZeroBar
    /// (pipe inexistente) muestra en el acto, sin salto asíncrono.
    /// </summary>
    private void ShowResolvingAnchor()
    {
        if (!ZeroBarClient.IsRunning()) { ShowLauncher(); return; }
        _showPending = true;
        ShowAfterAnchorQuery(++_showVersion);
    }

    // async void a propósito: corre en el hilo de UI y una excepción llega al DispatcherUnhandledException como antes (ZeroBarClient no lanza).
    private async void ShowAfterAnchorQuery(int version)
    {
        StartAnchor? anchor = await ZeroBarClient.QueryStartAnchorAsync(); // retoma en el hilo de UI
        if (version != _showVersion) return; // llegó otra orden (cancelación, toggle-at, otro pedido) mientras se consultaba
        if (anchor is null) ShowLauncher();
        else ShowAnchored(anchor.Edge, anchor.X, anchor.Y);
    }

    private void ShowLauncher(Action? place = null, bool fromTop = false)
    {
        _showVersion++; // cualquier consulta pendiente queda obsoleta
        _showPending = false;
        _previous.Capture(_hwnd); // la ventana que tenía el foco, para pegar de vuelta ahí
        if (_appearance.Effective == BackdropKind.Transparent) ApplyTint(); // el usuario pudo apagar la transparencia de Windows con la app abierta
        _vm.OnShown();
        _wasSubView = _vm.IsSubView;
        if (place is null)
            fromTop = WindowPlacement.PlaceDefaultOnCursorMonitor(_hwnd, Width, Height, BottomMarginDip, _lastAnchorEdge) == AnchorEdge.Top;
        else place();
        Show();
        ForegroundWindow.ForceForeground(_hwnd);
        Activate();
        SearchBox.Focus();
        // Apertura (opacidad + desplazamiento + escala) y aparición escalonada del Inicio: ambas por Motion (apagables).
        // El layout se fuerza acá para que los contenedores existan antes del primer frame.
        Motion.Open(Root, RootScale, RootShift, fromTop ? -12 : 12);
        if (Motion.ShouldAnimate)
        {
            HomeView.UpdateLayout();
            Motion.RevealStaggered(HomeView);
        }
        PerfLog.LogFirstRender("show");
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(LauncherViewModel.SelectedPreview):
                ApplyPreview(_vm.SelectedPreview);
                break;
            case nameof(LauncherViewModel.SelectedItem) when _vm.SelectedItem is { } item:
                Dispatcher.BeginInvoke(DispatcherPriority.Background, () => ResultList.ScrollIntoView(item));
                break;
            case nameof(LauncherViewModel.SelectedCategoryRow) when _vm.SelectedCategoryRow is { } row:
                Dispatcher.BeginInvoke(DispatcherPriority.Background, () => CategoryList.ScrollIntoView(row));
                break;
            case nameof(LauncherViewModel.IsResultsMode) when _vm.IsResultsMode && IsVisible:
                Motion.Fade(ResultList, 90); // Inicio → resultados
                break;
            case nameof(LauncherViewModel.IsSubView) when IsVisible && _vm.IsSubView != _wasSubView:
                // Drill-in (categoría o modo Anclar): el contenido entra desde la derecha; al volver, desde la izquierda.
                _wasSubView = _vm.IsSubView;
                if (_vm.IsSubView) Motion.SlideIn(_vm.IsPinMode ? PinView : CategoryView, 16, 150);
                else Motion.SlideIn(HomeContent, -16, 150);
                break;
            case nameof(LauncherViewModel.IsSubView):
                _wasSubView = _vm.IsSubView;
                break;
            case nameof(LauncherViewModel.SelectedPinRow) when _vm.SelectedPinRow is { } pin:
                Dispatcher.BeginInvoke(DispatcherPriority.Background, () => PinList.ScrollIntoView(pin));
                break;
            case nameof(LauncherViewModel.IsPanelOpen) when _vm.IsPanelOpen && IsVisible:
                Motion.Pop(PanelCard, 0.96, 120); // origen abajo a la derecha (RenderTransformOrigin="1,1")
                break;
            case nameof(LauncherViewModel.PanelMode):
                Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
                {
                    if (_vm.PanelMode == PanelMode.Actions) PanelFilterBox.Focus();
                    else if (_vm.PanelMode == PanelMode.Rename)
                    {
                        // Nombre actual con la parte sin extensión seleccionada.
                        RenameBox.Focus();
                        var (start, length) = _vm.RenameSelection;
                        RenameBox.Select(start, length);
                    }
                    else SearchBox.Focus();
                });
                break;
        }
    }

    // --- Panel de acciones: scroll y menú real de Windows ---------------------------------------------------------

    /// <summary>Con las flechas, la acción seleccionada se hace visible si el panel scrollea.</summary>
    private void OnPanelSelectionChanged()
    {
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            foreach (var a in _vm.PanelItems)
            {
                if (!a.IsSelected) continue;
                (PanelList.ItemContainerGenerator.ContainerFromItem(a) as FrameworkElement)?.BringIntoView();
                break;
            }
        });
    }

    private const double PanelWidthDip = 300, PanelRightMarginDip = 12, PanelBottomMarginDip = 46;

    /// <summary>
    /// "Mostrar más opciones": el menú contextual real de Windows, con su esquina inferior izquierda donde está el panel de
    /// acciones y la launcher como dueña. La launcher no se oculta mientras el menú está abierto; si el usuario eligió un
    /// comando se oculta (el comando abre su propia ventana). Se difiere un turno para salir del evento que lo pidió.
    /// </summary>
    private Task<bool> ShowShellMenuAsync(string path)
    {
        var tcs = new TaskCompletionSource<bool>();
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            bool invoked = false;
            var source = HwndSource.FromHwnd(_hwnd);
            HwndSourceHook hook = (nint hwnd, int msg, nint wParam, nint lParam, ref bool handled) =>
            {
                if (!ShellContextMenu.TryHandleMessage((uint)msg, wParam, lParam, out nint result)) return 0;
                handled = true;
                return result;
            };
            var pt = PointToScreen(new Point(ActualWidth - PanelRightMarginDip - PanelWidthDip, ActualHeight - PanelBottomMarginDip));
            _menuOpen = true;
            source?.AddHook(hook);
            try { invoked = ShellContextMenu.Show(_hwnd, path, (int)pt.X, (int)pt.Y); }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine("Menú real: " + ex); }
            finally
            {
                source?.RemoveHook(hook);
                _menuOpen = false;
            }
            // Eligió un comando, o cerró el menú haciendo clic en otra ventana: la launcher se oculta; si no, sigue.
            if (invoked || !IsActive) Hide();
            tcs.SetResult(invoked);
        });
        return tcs.Task;
    }

    // --- Vista previa -------------------------------------------------------------------------------------------

    private const double PreviewWidthDip = 280;
    private const double PreviewPaddingDip = 12;
    private const int PreviewMaxChars = 2000;

    private static readonly GridLength DetailDefaultWidth = new(42, GridUnitType.Star);

    private void ClearPreview()
    {
        _previewVersion++;
        PreviewImage.Source = null;
        PreviewImage.Clip = null;
    }

    /// <summary>
    /// Con vista previa: panel fijo de 280 px que reemplaza al detalle; sin ella, vuelve el detalle normal.
    /// La imagen se decodifica fuera del hilo UI, al ancho real × DPI, sin caché (solo la seleccionada).
    /// </summary>
    private void ApplyPreview(ResultPreview? p)
    {
        int version = ++_previewVersion;
        if (p is null)
        {
            PreviewPanel.Visibility = Visibility.Collapsed;
            DetailHost.Visibility = Visibility.Visible;
            DetailColumn.Width = DetailDefaultWidth;
            PreviewImage.Source = null;
            PreviewImage.Clip = null;
            return;
        }

        DetailColumn.Width = new GridLength(PreviewWidthDip);
        DetailHost.Visibility = Visibility.Collapsed;
        PreviewPanel.Visibility = Visibility.Visible;
        PreviewMeta.ItemsSource = p.Meta;

        PreviewText.Visibility = p.Text is null ? Visibility.Collapsed : Visibility.Visible;
        PreviewText.Text = p.Text is null ? "" : p.Text.Length > PreviewMaxChars ? p.Text[..PreviewMaxChars] + "…" : p.Text;
        PreviewFiles.Visibility = p.Files is null ? Visibility.Collapsed : Visibility.Visible;
        PreviewFiles.ItemsSource = p.Files;

        PreviewImage.Source = null;
        PreviewImage.Clip = null;
        if (p.ImagePath is not { } path)
        {
            PreviewImage.Visibility = Visibility.Collapsed;
            return;
        }
        PreviewImage.Visibility = Visibility.Visible;

        double availW = PreviewWidthDip - 2 * PreviewPaddingDip;
        double availH = Math.Max(120, ContentHost.ActualHeight - 2 * PreviewPaddingDip - 70);
        double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        _ = Task.Run(() => DecodePreview(path, availW, availH, dpi)).ContinueWith(t =>
        {
            if (version != _previewVersion || t.IsFaulted || t.Result is not { } r) return;
            PreviewImage.Width = r.Width;
            PreviewImage.Height = r.Height;
            PreviewImage.Clip = new RectangleGeometry(new Rect(0, 0, r.Width, r.Height), 4, 4);
            PreviewImage.Source = r.Image;
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    private sealed record DecodedPreview(System.Windows.Media.Imaging.BitmapImage Image, double Width, double Height);

    private static DecodedPreview? DecodePreview(string path, double availW, double availH, double dpi)
    {
        try
        {
            int pw, ph;
            var decoder = System.Windows.Media.Imaging.BitmapDecoder.Create(new Uri(path),
                System.Windows.Media.Imaging.BitmapCreateOptions.DelayCreation | System.Windows.Media.Imaging.BitmapCreateOptions.IgnoreColorProfile,
                System.Windows.Media.Imaging.BitmapCacheOption.None);
            pw = decoder.Frames[0].PixelWidth;
            ph = decoder.Frames[0].PixelHeight;
            if (pw <= 0 || ph <= 0) return null;

            // Tamaño en DIPs que ocupa con Stretch=Uniform dentro del panel.
            double scale = Math.Min(availW / pw, availH / ph);
            double w = Math.Max(1, pw * scale), h = Math.Max(1, ph * scale);
            int decodeW = (int)Math.Min(pw, Math.Ceiling(w * dpi));

            var bmp = new System.Windows.Media.Imaging.BitmapImage();
            bmp.BeginInit();
            bmp.UriSource = new Uri(path);
            bmp.DecodePixelWidth = decodeW;
            bmp.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
            bmp.CreateOptions = System.Windows.Media.Imaging.BitmapCreateOptions.IgnoreColorProfile;
            bmp.EndInit();
            bmp.Freeze();
            return new DecodedPreview(bmp, w, h);
        }
        catch
        {
            return null;
        }
    }


    // --- Teclado ------------------------------------------------------------------------------------------------

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var mods = Keyboard.Modifiers;
        bool ctrl = mods == ModifierKeys.Control;

        // Confirmación de acciones destructivas: cualquier tecla que no sea Enter (ni un modificador solo) la cancela.
        if (key is not (Key.Enter or Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift
                or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin))
            _vm.CancelConfirm();

        if (_vm.IsPanelOpen)
        {
            if (_vm.IsShortcut(ShortcutIds.LauncherActions, key, mods))
            {
                _vm.ClosePanel();
                e.Handled = true;
                return;
            }
            if (_vm.PanelMode == PanelMode.Rename)
            {
                // Enter confirma, Esc vuelve a la lista de acciones; el resto es de la caja de texto.
                if (key == Key.Enter) _ = _vm.CommitRenameAsync();
                else if (key == Key.Escape) _vm.CancelRename();
                else return;
                e.Handled = true;
                return;
            }
            switch (key)
            {
                case Key.Escape: _vm.ClosePanel(); break;
                case Key.Down: _vm.MovePanel(1); break;
                case Key.Up: _vm.MovePanel(-1); break;
                case Key.Enter: _vm.RunPanelSelected(); break;
                default:
                    // El menú de energía no tiene filtro: no dejar pasar texto a la búsqueda.
                    if (_vm.PanelMode == PanelMode.Power && key is not (Key.LeftCtrl or Key.RightCtrl or Key.LeftShift
                            or Key.RightShift or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin)) break;
                    return;
            }
            e.Handled = true;
            return;
        }

        if (_vm.IsShortcut(ShortcutIds.LauncherActions, key, mods))
        {
            _vm.TogglePanel();
            e.Handled = true;
            return;
        }
        if (_vm.IsShortcut(ShortcutIds.LauncherSettings, key, mods))
        {
            _vm.RequestSettings();
            e.Handled = true;
            return;
        }

        switch (key)
        {
            case Key.Escape:
                if (_vm.Escape()) Hide();
                e.Handled = true;
                return;
            case Key.Down when mods == ModifierKeys.None: e.Handled = _vm.MoveVertical(1); return;
            case Key.Up when mods == ModifierKeys.None: e.Handled = _vm.MoveVertical(-1); return;
            case Key.Left when mods == ModifierKeys.None: e.Handled = _vm.MoveHorizontal(-1); return;
            // → con el cursor al final del texto y una carpeta seleccionada: entra (exploración); si no, mueve el cursor / la grilla.
            case Key.Right when mods == ModifierKeys.None && CaretAtEnd() && _vm.TryEnterSelectedFolder(): e.Handled = true; return;
            case Key.Right when mods == ModifierKeys.None: e.Handled = _vm.MoveHorizontal(1); return;
            case Key.Tab when mods is ModifierKeys.None or ModifierKeys.Shift:
                // En los resultados, Tab sobre una carpeta la explora (acción "Explorar en ZeroStart"); en el Inicio cambia de zona.
                if (mods == ModifierKeys.None && _vm.IsResultsMode && _vm.TryRunShortcut(key, mods)) { e.Handled = true; return; }
                _vm.CycleZone(mods == ModifierKeys.Shift);
                e.Handled = true;
                return;
            case Key.Enter:
                if (!_vm.TryRunShortcut(key, mods))
                {
                    if (mods == ModifierKeys.None) _vm.ActivateSelected(false);
                    else if (_vm.IsShortcut(ShortcutIds.LauncherSecondary, key, mods)) _vm.ActivateSelected(true);
                }
                e.Handled = true;
                return;
            // Retroceso con el texto terminado en barra (y el cursor al final): sube a la carpeta padre.
            case Key.Back when mods == ModifierKeys.None && CaretAtEnd() && _vm.TryExploreUp():
                e.Handled = true;
                return;
            case Key.Back when mods == ModifierKeys.None && _vm.Text.Length == 0 && _vm.IsSubView:
                _vm.GoBack();
                e.Handled = true;
                return;
        }

        if (ctrl && PinnedIndex(key) is int n)
        {
            _vm.OpenPinned(n);
            e.Handled = true;
            return;
        }
        if ((mods != ModifierKeys.None || key is >= Key.F1 and <= Key.F24) && _vm.TryRunShortcut(key, mods)) e.Handled = true;
        else if (_vm.IsShortcut(ShortcutIds.LauncherSecondary, key, mods)) { _vm.ActivateSelected(true); e.Handled = true; }
    }

    private bool CaretAtEnd() => SearchBox.SelectionLength == 0 && SearchBox.CaretIndex == SearchBox.Text.Length;

    private static int? PinnedIndex(Key key) => key switch
    {
        >= Key.D1 and <= Key.D9 => key - Key.D1,
        >= Key.NumPad1 and <= Key.NumPad9 => key - Key.NumPad1,
        _ => null,
    };

    private void SearchBox_PreviewTextInput(object sender, TextCompositionEventArgs e) => _vm.FocusSearchZone();

    // --- Mouse --------------------------------------------------------------------------------------------------

    private static T? Ctx<T>(object sender) where T : class => (sender as FrameworkElement)?.DataContext as T;

    private void Tile_PreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        _dragged = false;
        _dragOrigin = e.GetPosition(null);
        _dragCandidate = Ctx<TileVm>(sender);
    }

    private void Tile_MouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _dragCandidate is not { App: { } app, IsSuggestion: false } || _vm.IsCategoryView) return;
        var d = e.GetPosition(null) - _dragOrigin;
        if (Math.Abs(d.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(d.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        _dragged = true;
        _dragCandidate = null;
        DragDrop.DoDragDrop((DependencyObject)sender, new DataObject(PinFormat, app.Id), DragDropEffects.Move);
    }

    private void Tile_MouseUp(object sender, MouseButtonEventArgs e)
    {
        _dragCandidate = null;
        if (_dragged) { _dragged = false; return; }
        if (Ctx<TileVm>(sender) is { } t) _vm.ActivateTile(t);
    }

    private void Tile_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(PinFormat) && !_vm.IsCategoryView ? DragDropEffects.Move : DragDropEffects.None;
        e.Handled = true;
    }

    private void Tile_Drop(object sender, DragEventArgs e)
    {
        if (_vm.IsCategoryView || e.Data.GetData(PinFormat) is not string id || Ctx<TileVm>(sender) is not { } target) return;
        if (target.App?.Id != id) _vm.MovePinned(id, target);
        e.Handled = true;
    }

    private void Tile_RightUp(object sender, MouseButtonEventArgs e)
    {
        if (Ctx<TileVm>(sender) is { App: not null } t) { _vm.ContextHome(t); e.Handled = true; }
    }

    private void Recent_RightUp(object sender, MouseButtonEventArgs e)
    {
        if (Ctx<RecentVm>(sender) is { } r) { _vm.ContextHome(r); e.Handled = true; }
    }

    private void Row_RightUp(object sender, MouseButtonEventArgs e)
    {
        if (Ctx<ItemRowVm>(sender) is { } r) { _vm.ContextRow(r); e.Handled = true; }
    }

    private void Recent_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (Ctx<RecentVm>(sender) is { } r) _vm.ActivateRecent(r);
    }

    private void Category_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (Ctx<CategoryVm>(sender) is { } c) _vm.OpenCategoryByName(c.Name);
    }

    private void Chip_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (Ctx<PrefixChipVm>(sender) is not { } chip) return;
        _vm.InsertPrefix(chip);
        SearchBox.Focus();
        SearchBox.CaretIndex = SearchBox.Text.Length;
        e.Handled = true;
    }

    private void Pin_Click(object sender, RoutedEventArgs e)
    {
        if (Ctx<TileVm>(sender) is { } t) _vm.PinSuggestion(t);
        e.Handled = true;
    }

    private void Breadcrumb_MouseUp(object sender, MouseButtonEventArgs e) => _vm.GoBack();

    private bool MouseReallyMoved(MouseEventArgs e)
    {
        var p = e.GetPosition(this);
        if (p == _lastMouse) return false;
        _lastMouse = p;
        return true;
    }

    private void Row_MouseMove(object sender, MouseEventArgs e)
    {
        if (MouseReallyMoved(e) && Ctx<ItemRowVm>(sender) is { } r) _vm.SelectRow(r);
    }

    private void Row_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (Ctx<ItemRowVm>(sender) is not { } r) return;
        _vm.SelectRow(r);
        _vm.ActivateSelected(false);
    }

    private void PinRow_MouseMove(object sender, MouseEventArgs e)
    {
        if (MouseReallyMoved(e) && Ctx<PinAppRowVm>(sender) is { } r) _vm.SelectPinRow(r);
    }

    private void PinRow_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (Ctx<PinAppRowVm>(sender) is { } r) _vm.TogglePinRow(r);
    }

    private void PinRow_RightUp(object sender, MouseButtonEventArgs e)
    {
        if (Ctx<PinAppRowVm>(sender) is { } r) { _vm.ContextPin(r); e.Handled = true; }
    }

    private void PinToggle_Click(object sender, RoutedEventArgs e)
    {
        if (Ctx<PinAppRowVm>(sender) is { } r) _vm.TogglePinRow(r);
        e.Handled = true;
    }

    private void PanelItem_MouseMove(object sender, MouseEventArgs e)
    {
        if (MouseReallyMoved(e) && Ctx<ActionVm>(sender) is { } a) _vm.SelectPanelItem(a);
    }

    private void PanelItem_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (Ctx<ActionVm>(sender) is { } a) _vm.RunPanelItem(a);
    }

    private void PanelBackdrop_MouseDown(object sender, MouseButtonEventArgs e)
    {
        _vm.ClosePanel();
        SearchBox.Focus();
    }

    private void Settings_Click(object sender, RoutedEventArgs e) => _vm.RequestSettings();

    private void Power_Click(object sender, RoutedEventArgs e) => _vm.TogglePowerMenu();
}
