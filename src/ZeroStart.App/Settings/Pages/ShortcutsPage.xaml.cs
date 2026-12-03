using System.Windows.Controls;

namespace ZeroStart.App.Settings.Pages;

/// <summary>Referencia de solo lectura de las teclas del launcher y los prefijos de búsqueda.</summary>
public partial class ShortcutsPage : Page
{
    private sealed record Row(string[] Chips, string Description);

    public ShortcutsPage()
    {
        InitializeComponent();
        Keys.ItemsSource = new Row[]
        {
            new(["↑", "↓"], "Mover la selección"),
            new(["←", "→"], "Moverse en la grilla de apps"),
            new(["Tab"], "Cambiar de zona en el Inicio"),
            new(["Enter"], "Ejecutar la acción principal"),
            new(["Ctrl", "Enter"], "Ejecutar la acción secundaria"),
            new(["Ctrl", "K"], "Abrir el panel de acciones"),
            new(["Esc"], "Limpiar el texto o cerrar"),
            new(["Ctrl", "1…9"], "Abrir la app anclada N"),
        };
        Prefixes.ItemsSource = new Row[]
        {
            new([">"], "Comandos del sistema y de ventanas"),
            new(["/"], "Archivos"),
            new(["="], "Calculadora"),
            new(["cb"], "Historial del portapapeles (cb + espacio)"),
            new(["w"], "Ventanas abiertas (w + espacio)"),
            new(["!"], "Snippets"),
        };
    }
}
