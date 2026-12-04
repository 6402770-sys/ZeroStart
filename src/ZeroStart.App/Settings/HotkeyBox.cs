using ZeroStart.Core.Localization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Wpf.Ui.Controls;
using ZeroStart.Core.Input;
using ZeroStart.Core.Search;
using ZeroStart.Core.Shortcuts;
using Button = Wpf.Ui.Controls.Button;
using TextBlock = System.Windows.Controls.TextBlock;

namespace ZeroStart.App.Settings;

public sealed class HotkeyValidatingEventArgs(string? value) : EventArgs
{
    public string? Value { get; } = value;
    /// <summary>Si se completa, el atajo se rechaza, se muestra el mensaje y se sigue grabando.</summary>
    public string? Error { get; set; }
}

/// <summary>
/// Grabador de atajos: muestra la combinación como chips; un clic entra en modo grabación (Esc cancela,
/// Backspace/Supr borra, una combinación con al menos un modificador se guarda). Mientras graba suspende los
/// atajos globales vía <see cref="Suspender"/> para que Alt+Space llegue a la ventana.
/// </summary>
public sealed class HotkeyBox : UserControl
{
    /// <summary>Texto canónico ("Ctrl+Alt+Left") o null/vacío = sin atajo.</summary>
    public static readonly DependencyProperty HotkeyProperty = DependencyProperty.Register(
        nameof(Hotkey), typeof(string), typeof(HotkeyBox), new PropertyMetadata(null, (d, _) => ((HotkeyBox)d).Render()));

    /// <summary>Suspensor por defecto (lo fija la ventana de configuración al crearse).</summary>
    public static IHotkeySuspender? DefaultSuspender { get; set; }

    private readonly Border _box = new()
    {
        Height = 32, MinWidth = 180, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4),
        Focusable = true, FocusVisualStyle = null, Cursor = Cursors.Hand, Padding = new Thickness(6, 0, 6, 0),
    };
    private readonly Button _clear;
    private bool _recording;
    private bool _suspended;
    private string? _message;

    public event EventHandler<HotkeyValidatingEventArgs>? Validating;
    /// <summary>Se dispara al guardar o borrar; el argumento es el nuevo valor (null = sin atajo).</summary>
    public event EventHandler<string?>? HotkeyCommitted;

    public string? Hotkey { get => (string?)GetValue(HotkeyProperty); set => SetValue(HotkeyProperty, value); }
    public IHotkeySuspender? Suspender { get; set; }

    /// <summary>Modo atajo de acción del launcher: acepta Enter, Backspace, coma…, no usa el botón de quitar y no admite Win.</summary>
    public bool ActionMode { get; set; }

    public HotkeyBox()
    {
        _clear = new Button
        {
            Appearance = ControlAppearance.Transparent, Width = 32, Height = 32, Padding = new Thickness(0),
            Margin = new Thickness(4, 0, 0, 0), ToolTip = L.T("Quitar atajo", "Remove shortcut"),
            FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 14, Content = "",
        };
        _clear.Click += (_, _) => Commit(null);
        var grid = new Grid { ColumnDefinitions = { new ColumnDefinition(), new ColumnDefinition { Width = GridLength.Auto } } };
        Grid.SetColumn(_clear, 1);
        grid.Children.Add(_box);
        grid.Children.Add(_clear);
        Content = grid;
        HorizontalAlignment = HorizontalAlignment.Right;

        _box.MouseLeftButtonDown += (_, e) => { StartRecording(); e.Handled = true; };
        _box.PreviewKeyDown += OnBoxKeyDown;
        _box.LostKeyboardFocus += (_, _) => StopRecording();
        Unloaded += (_, _) => StopRecording();
        Render();
    }

    private void StartRecording()
    {
        if (!_recording)
        {
            _recording = true;
            _message = null;
            var s = Suspender ?? DefaultSuspender;
            if (s is not null) { s.Suspend(); _suspended = true; }
            Render();
        }
        _box.Focus();
    }

    private void StopRecording()
    {
        if (!_recording) return;
        _recording = false;
        _message = null;
        if (_suspended) { (Suspender ?? DefaultSuspender)?.Resume(); _suspended = false; }
        Render();
    }

    private void OnBoxKeyDown(object sender, KeyEventArgs e)
    {
        if (!_recording)
        {
            if (e.Key is Key.Enter or Key.Space) { StartRecording(); e.Handled = true; }
            return;
        }
        e.Handled = true;
        Key key = e.Key switch { Key.System => e.SystemKey, Key.ImeProcessed => e.ImeProcessedKey, _ => e.Key };
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift
            or Key.LWin or Key.RWin or Key.None or Key.DeadCharProcessed) return;
        var mods = Keyboard.Modifiers;
        if (key == Key.Escape && mods == ModifierKeys.None) { Keyboard.ClearFocus(); StopRecording(); return; }
        if (!ActionMode && key is Key.Back or Key.Delete && mods == ModifierKeys.None) { Commit(null); return; }

        if (ActionMode)
        {
            if ((mods & ModifierKeys.Windows) != 0) { Show(L.T("Win no se admite en los atajos del launcher", "Win is not allowed in launcher shortcuts")); return; }
            // Sin modificador: lo decide el validador de la fila (solo F2, Shift+F10, Tab… lo admiten).
            if (ActionKeyName(key) is not { } name) { Show(L.T("Esa tecla no se admite en un atajo", "That key is not allowed in a shortcut")); return; }
            string atext = ShortcutText.Format(new Shortcut((mods & ModifierKeys.Control) != 0, (mods & ModifierKeys.Shift) != 0,
                (mods & ModifierKeys.Alt) != 0, name));
            var aargs = new HotkeyValidatingEventArgs(atext);
            Validating?.Invoke(this, aargs);
            if (aargs.Error is not null) { Show(aargs.Error); return; }
            Commit(atext);
            return;
        }

        var m = HotkeyModifiers.None;
        if ((mods & ModifierKeys.Control) != 0) m |= HotkeyModifiers.Control;
        if ((mods & ModifierKeys.Alt) != 0) m |= HotkeyModifiers.Alt;
        if ((mods & ModifierKeys.Shift) != 0) m |= HotkeyModifiers.Shift;
        if ((mods & ModifierKeys.Windows) != 0) m |= HotkeyModifiers.Win;
        if (m == HotkeyModifiers.None) { Show(L.T("Usá al menos Ctrl, Alt, Shift o Win", "Use at least Ctrl, Alt, Shift or Win")); return; }

        var hk = new Hotkey(m, (ushort)KeyInterop.VirtualKeyFromKey(key));
        string text = hk.ToString();
        if (!ZeroStart.Core.Input.Hotkey.TryParse(text, out _)) { Show(L.T("Esa tecla no se admite en un atajo", "That key is not allowed in a shortcut")); return; }

        var args = new HotkeyValidatingEventArgs(text);
        Validating?.Invoke(this, args);
        if (args.Error is not null) { Show(args.Error); return; }
        Commit(text);
    }

    /// <summary>Nombre canónico (ShortcutText) de una tecla de WPF o null si no se admite.</summary>
    private static string? ActionKeyName(Key key)
    {
        if (key is >= Key.A and <= Key.Z) return key.ToString();
        if (key is >= Key.D0 and <= Key.D9) return ((char)('0' + (key - Key.D0))).ToString();
        if (key is >= Key.F1 and <= Key.F24) return "F" + (key - Key.F1 + 1);
        return key switch
        {
            Key.Return => "Enter", Key.Tab => "Tab", Key.Space => "Space", Key.Back => "Backspace", Key.Delete => "Delete",
            Key.Insert => "Insert", Key.Home => "Home", Key.End => "End", Key.PageUp => "PageUp", Key.PageDown => "PageDown",
            Key.OemComma => "OemComma", Key.OemPeriod => "OemPeriod", Key.OemMinus => "OemMinus", Key.OemPlus => "OemPlus",
            _ => null,
        };
    }

    private void Show(string message)
    {
        _message = message;
        Render();
    }

    private void Commit(string? value)
    {
        SetCurrentValue(HotkeyProperty, value);
        StopRecording();
        HotkeyCommitted?.Invoke(this, value);
        Keyboard.ClearFocus();
    }

    private void Render()
    {
        _clear.Visibility = !ActionMode && !_recording && !string.IsNullOrEmpty(Hotkey) ? Visibility.Visible : Visibility.Collapsed;
        _box.SetResourceReference(Border.BorderBrushProperty, _recording ? "AccentFillColorDefaultBrush" : "ControlStrokeColorDefaultBrush");
        _box.SetResourceReference(Border.BackgroundProperty, _recording ? "ControlFillColorInputActiveBrush" : "ControlFillColorDefaultBrush");
        _box.BorderThickness = new Thickness(_recording ? 2 : 1);

        if (_recording)
        {
            _box.Child = Label(_message ?? L.T("Presioná la combinación…", "Press the combination…"), _message is null ? "TextFillColorPrimaryBrush" : "SystemFillColorCriticalBrush");
            return;
        }
        if (string.IsNullOrEmpty(Hotkey))
        {
            _box.Child = Label(L.T("Sin atajo", "No shortcut"), "TextFillColorTertiaryBrush");
            return;
        }
        var panel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (var part in Hotkey.Split('+'))
        {
            var chip = new Border
            {
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4), Padding = new Thickness(6, 2, 6, 2),
                Margin = new Thickness(0, 0, 4, 0),
                Child = new TextBlock { Text = ActionMode ? ShortcutText.DisplayKey(part) : part, FontSize = 12, VerticalAlignment = VerticalAlignment.Center },
            };
            chip.SetResourceReference(Border.BorderBrushProperty, "ControlStrongStrokeColorDefaultBrush");
            ((TextBlock)chip.Child).SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorPrimaryBrush");
            panel.Children.Add(chip);
        }
        _box.Child = panel;
    }

    private static TextBlock Label(string text, string brushKey)
    {
        var t = new TextBlock { Text = text, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        t.SetResourceReference(TextBlock.ForegroundProperty, brushKey);
        return t;
    }
}
