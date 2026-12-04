using ZeroStart.Core.Localization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Wpf.Ui.Controls;
using ZeroStart.Core.Settings;
using ZeroStart.Core.Shortcuts;
using Button = Wpf.Ui.Controls.Button;
using TextBlock = System.Windows.Controls.TextBlock;
using TextBox = Wpf.Ui.Controls.TextBox;

namespace ZeroStart.App.Settings.Pages;

/// <summary>Prefijos de búsqueda y atajos del launcher configurables, más la referencia de las teclas fijas.</summary>
public partial class ShortcutsPage : Page
{
    private sealed record Row(string[] Chips, string Description);

    /// <summary>Un renglón configurable: sabe volver a pintar su valor efectivo.</summary>
    private sealed class Entry(Action refresh) { public Action Refresh { get; } = refresh; }

    private readonly SettingsContext _ctx;
    private readonly ContentDialogHost _host;
    private readonly List<Entry> _entries = [];
    private bool _refreshing;

    public ShortcutsPage(SettingsContext ctx, ContentDialogHost host)
    {
        _ctx = ctx;
        _host = host;
        InitializeComponent();
        Keys.ItemsSource = new Row[]
        {
            new(["↑", "↓"], L.T("Mover la selección", "Move the selection")),
            new(["←", "→"], L.T("Moverse en la grilla de apps", "Move around the apps grid")),
            new(["Tab"], L.T("Cambiar de zona en el Inicio o entrar a una carpeta", "Switch zones on Home or enter a folder")),
            new(["Enter"], L.T("Ejecutar la acción principal", "Run the main action")),
            new(["Esc"], L.T("Limpiar el texto o cerrar", "Clear the text or close")),
            new(["⌫"], L.T("Volver (categoría, Anclar apps) o subir de carpeta", "Go back (category, Pin apps) or go up a folder")),
            new(["Ctrl", "1…9"], L.T("Abrir la app anclada N", "Open pinned app N")),
        };
        foreach (var d in ShortcutCatalog.Prefixes) PrefixPanel.Children.Add(BuildPrefix(d));
        foreach (var d in ShortcutCatalog.Actions) ActionPanel.Children.Add(BuildAction(d));
        Loaded += (_, _) => _ctx.Shortcuts.Changed += OnMapChanged;
        Unloaded += (_, _) => _ctx.Shortcuts.Changed -= OnMapChanged;
    }

    private void OnMapChanged() => Dispatcher.BeginInvoke(() =>
    {
        _refreshing = true;
        try { foreach (var e in _entries) e.Refresh(); }
        finally { _refreshing = false; }
    });

    private static string Visible(string prefix) => prefix.Replace(' ', '␣');

    private static Button ResetButton(string tooltip) => new()
    {
        Appearance = ControlAppearance.Transparent, Width = 32, Height = 32, Padding = new Thickness(0),
        Margin = new Thickness(4, 0, 0, 0), ToolTip = tooltip, VerticalAlignment = VerticalAlignment.Center,
        FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 14, Content = "",
    };

    private static TextBlock ErrorBlock()
    {
        var t = new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed, Margin = new Thickness(12, 0, 0, 6) };
        t.SetResourceReference(TextBlock.ForegroundProperty, "SystemFillColorCriticalBrush");
        return t;
    }

    // --- Prefijos ----------------------------------------------------------------------------------------------

    private FrameworkElement BuildPrefix(PrefixDef def)
    {
        var map = _ctx.Shortcuts;
        var box = new TextBox { Width = 96, FontFamily = new FontFamily("Cascadia Mono, Consolas"), VerticalAlignment = VerticalAlignment.Center, MaxLength = 16 };
        var visible = new TextBlock { FontFamily = new FontFamily("Cascadia Mono, Consolas"), FontSize = 12, MinWidth = 48, TextAlignment = TextAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
        visible.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");
        var reset = ResetButton(L.T("Restablecer", "Reset"));
        var error = ErrorBlock();
        var card = new SettingCard
        {
            Title = def.Title,
            Description = L.T($"{def.Description}. Por defecto: {Visible(def.Default)}", $"{def.Description}. Default: {Visible(def.Default)}"),
        };
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(visible);
        row.Children.Add(box);
        row.Children.Add(reset);
        card.Content = row;

        void Refresh()
        {
            string cur = map.Prefix(def.Id);
            box.Text = cur;
            visible.Text = Visible(cur);
            reset.Visibility = cur == def.Default ? Visibility.Collapsed : Visibility.Visible;
            error.Visibility = Visibility.Collapsed;
        }

        void Commit()
        {
            if (_refreshing) return;
            string text = box.Text;
            if (text == map.Prefix(def.Id)) { error.Visibility = Visibility.Collapsed; return; }
            string? err = map.ValidatePrefix(def.Id, text);
            if (err is not null)
            {
                error.Text = err;
                error.Visibility = Visibility.Visible;
                return;
            }
            error.Visibility = Visibility.Collapsed;
            SaveOverride(prefixId: def.Id, prefixValue: text == def.Default ? null : text);
        }

        box.TextChanged += (_, _) => visible.Text = Visible(box.Text);
        box.LostKeyboardFocus += (_, _) => Commit();
        box.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { Commit(); e.Handled = true; }
        };
        reset.Click += (_, _) => SaveOverride(prefixId: def.Id, prefixValue: null);

        Refresh();
        _entries.Add(new Entry(Refresh));
        var wrap = new StackPanel();
        wrap.Children.Add(card);
        wrap.Children.Add(error);
        return wrap;
    }

    // --- Atajos de acciones ------------------------------------------------------------------------------------

    private FrameworkElement BuildAction(ActionDef def)
    {
        var map = _ctx.Shortcuts;
        var hk = new HotkeyBox { ActionMode = true, Suspender = _ctx.Hotkeys, VerticalAlignment = VerticalAlignment.Center };
        var reset = ResetButton(L.T("Restablecer", "Reset"));
        var card = new SettingCard { Title = def.Title };
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(hk);
        row.Children.Add(reset);
        card.Content = row;

        void Refresh()
        {
            string cur = map.ActionText(def.Id);
            hk.Hotkey = cur;
            reset.Visibility = cur == ActionDefault(def) ? Visibility.Collapsed : Visibility.Visible;
        }

        hk.Validating += (_, e) => e.Error = map.ValidateAction(def.Id, e.Value);
        hk.HotkeyCommitted += (_, value) =>
        {
            if (_refreshing || value is null) return;
            SaveOverride(actionId: def.Id, actionValue: value == ActionDefault(def) ? null : value);
        };
        reset.Click += (_, _) => SaveOverride(actionId: def.Id, actionValue: null);

        Refresh();
        _entries.Add(new Entry(Refresh));
        return card;
    }

    private static string ActionDefault(ActionDef def)
    {
        return ShortcutText.TryParse(def.Default, out var s) ? ShortcutText.Format(s) : ""; // "" = sin atajo por defecto
    }

    /// <summary>Guarda (o quita, con null) un override; el ShortcutMap se reconstruye solo con el Changed del store.</summary>
    private void SaveOverride(string? prefixId = null, string? prefixValue = null, string? actionId = null, string? actionValue = null)
    {
        _ctx.Update(s =>
        {
            var prefixes = new Dictionary<string, string>(s.Shortcuts.Prefixes);
            var actions = new Dictionary<string, string>(s.Shortcuts.Actions);
            if (prefixId is not null) { if (prefixValue is null) prefixes.Remove(prefixId); else prefixes[prefixId] = prefixValue; }
            if (actionId is not null) { if (actionValue is null) actions.Remove(actionId); else actions[actionId] = actionValue; }
            return s with { Shortcuts = new ShortcutSettings { Prefixes = prefixes, Actions = actions } };
        });
        // Si el valor no cambió el store igual dispara Changed, pero el map no: repintar para quitar errores/valores sueltos.
        OnMapChanged();
    }

    private async void ResetAll_Click(object sender, RoutedEventArgs e)
    {
        if (!await EntryDialogs.ConfirmAsync(_host, L.T("Restablecer atajos", "Reset shortcuts"),
                L.T("Se van a restaurar todos los prefijos y atajos a sus valores por defecto.", "All prefixes and shortcuts will be restored to their defaults."), L.T("Restablecer", "Reset"))) return;
        _ctx.Update(s => s with { Shortcuts = new ShortcutSettings() });
        OnMapChanged();
    }
}
