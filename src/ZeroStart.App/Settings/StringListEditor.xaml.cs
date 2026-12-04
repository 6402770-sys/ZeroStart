using ZeroStart.Core.Localization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace ZeroStart.App.Settings;

/// <summary>Lista editable de textos: filas de 40 px con eliminar y fila de alta (texto o selector de carpeta).</summary>
public partial class StringListEditor : UserControl
{
    private sealed record Row(string Value, string Display);

    private IReadOnlyList<string> _items = [];

    public StringListEditor()
    {
        InitializeComponent();
        SettingsUi.ForwardWheel(List);
    }

    /// <summary>Se dispara con la lista nueva tras agregar o eliminar.</summary>
    public event Action<IReadOnlyList<string>>? ItemsChanged;

    public string Placeholder { get => Input.PlaceholderText; set => Input.PlaceholderText = value; }

    /// <summary>Con true la fila de alta es un botón "Agregar carpeta…" que abre el selector de carpetas.</summary>
    public bool PickFolder
    {
        get;
        set
        {
            field = value;
            Input.Visibility = value ? Visibility.Collapsed : Visibility.Visible;
            AddButton.Content = value ? L.T("Agregar carpeta…", "Add folder…") : L.T("Agregar", "Add");
            Grid.SetColumn(AddButton, value ? 0 : 1);
            Grid.SetColumnSpan(AddButton, value ? 2 : 1);
            AddButton.HorizontalAlignment = value ? HorizontalAlignment.Left : HorizontalAlignment.Stretch;
        }
    }

    /// <summary>Cómo se muestra cada valor (ej. variables de entorno expandidas).</summary>
    public Func<string, string>? Display { get; set; }

    public void SetItems(IReadOnlyList<string> items)
    {
        _items = items;
        List.ItemsSource = items.Select(i => new Row(i, Display?.Invoke(i) ?? i)).ToList();
        Empty.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        List.Visibility = items.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private void Remove_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not Row row) return;
        HideError();
        Commit(_items.Where(i => !string.Equals(i, row.Value, StringComparison.Ordinal)).ToList());
    }

    private void Add_Click(object sender, RoutedEventArgs e)
    {
        if (PickFolder)
        {
            var dlg = new Microsoft.Win32.OpenFolderDialog { Title = L.T("Elegir carpeta para indexar", "Choose a folder to index") };
            if (dlg.ShowDialog(Window.GetWindow(this)) == true) TryAdd(dlg.FolderName);
        }
        else TryAdd(Input.Text);
    }

    private void Input_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        TryAdd(Input.Text);
    }

    private void TryAdd(string? raw)
    {
        string value = (raw ?? "").Trim();
        if (value.Length == 0) { ShowError(L.T("Escribí un valor.", "Type a value.")); return; }
        string key = Environment.ExpandEnvironmentVariables(value);
        foreach (var i in _items)
            if (string.Equals(Environment.ExpandEnvironmentVariables(i), key, StringComparison.OrdinalIgnoreCase))
            { ShowError(L.T("Ya está en la lista.", "It is already in the list.")); return; }
        HideError();
        Input.Text = "";
        Commit([.. _items, value]);
    }

    private void Commit(IReadOnlyList<string> next)
    {
        SetItems(next);
        ItemsChanged?.Invoke(next);
    }

    private void ShowError(string text) { Error.Text = text; Error.Visibility = Visibility.Visible; }
    private void HideError() => Error.Visibility = Visibility.Collapsed;
}
