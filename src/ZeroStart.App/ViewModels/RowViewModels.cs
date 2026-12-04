using ZeroStart.Core.Localization;
using System.Windows.Input;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using ZeroStart.App.Visuals;
using ZeroStart.Core.Apps;
using ZeroStart.Core.Home;
using ZeroStart.Core.Search;

namespace ZeroStart.App.ViewModels;

public abstract partial class SelectableVm : ObservableObject
{
    [ObservableProperty] private bool _isSelected;
}

/// <summary>Tile de la grilla (anclados, sugeridos o categoría). <see cref="IsAddTile"/> = "Anclar"; <see cref="IsSuggestion"/> = sugerido (con botón de pin al hover).</summary>
public sealed class TileVm(AppEntry? app, bool isSuggestion = false) : SelectableVm
{
    public AppEntry? App { get; } = app;
    public bool IsAddTile => App is null;
    public bool IsSuggestion { get; } = isSuggestion;
    public string Name => App?.Name ?? L.T("Anclar", "Pin");
    public IconRef? Icon => App?.Icon;
}

public sealed class TileRowVm(IReadOnlyList<TileVm> tiles)
{
    public IReadOnlyList<TileVm> Tiles { get; } = tiles;
}

/// <summary>Fila de Recientes: una app (frecencia) o un archivo reciente de Windows (el .lnk).</summary>
public sealed class RecentVm : SelectableVm
{
    public RecentVm(AppEntry app, string when) { App = app; When = when; Name = app.Name; Icon = app.Icon; }

    public RecentVm(RecentFile file, string when)
    {
        File = file;
        When = when;
        Name = file.Name;
        Icon = IconRef.FromPath(file.LnkPath);
    }

    public AppEntry? App { get; }
    public RecentFile? File { get; }
    public string Name { get; }
    public IconRef Icon { get; }
    public string When { get; }
}

/// <summary>Tarjeta de categoría del Inicio, con los colores de la paleta para el tema vigente.</summary>
public sealed class CategoryVm : SelectableVm
{
    public CategoryVm(string name, int count, bool dark)
    {
        Name = name;
        Count = count;
        Icon = IconRef.FromGlyph(Categories.GlyphFor(name));
        var set = CategoryBrushes.For(name, dark);
        TintBrush = set.Tint;
        ForegroundBrush = set.Foreground;
    }

    public string Name { get; }
    /// <summary>Nombre para mostrar (los por defecto se guardan en español); <see cref="Name"/> es el que se guarda y se abre.</summary>
    public string DisplayName => Categories.DisplayName(Name);
    public int Count { get; }
    public IconRef Icon { get; }
    public Brush TintBrush { get; }
    public Brush ForegroundBrush { get; }
}

/// <summary>Encabezado de categoría del selector "Anclar apps": glifo con el color de la paleta, nombre y conteo.</summary>
public sealed class PinHeaderRowVm : SelectableVm
{
    public PinHeaderRowVm(string name, int count, bool dark)
    {
        Name = Categories.DisplayName(name);
        Count = count;
        Icon = IconRef.FromGlyph(Categories.GlyphFor(name));
        ForegroundBrush = CategoryBrushes.For(name, dark).Foreground;
    }

    public string Name { get; }
    public int Count { get; }
    public IconRef Icon { get; }
    public Brush ForegroundBrush { get; }
}

/// <summary>Fila de app del selector "Anclar apps". <see cref="IsPinned"/> cambia el botón de pin (relleno/vacío).</summary>
public sealed partial class PinAppRowVm(AppEntry app, bool isPinned) : SelectableVm
{
    public AppEntry App { get; } = app;
    public string Name => App.Name;
    public IconRef Icon => App.Icon;
    [ObservableProperty] private bool _isPinned = isPinned;
}

/// <summary>Chip de prefijo del Inicio (solo mouse): al hacer clic escribe <see cref="Insert"/> en la búsqueda.</summary>
public sealed record PrefixChipVm(string Name, IconRef Icon, string Insert)
{
    /// <summary>El prefijo efectivo sin espacios finales ("cb ", ">" …) para mostrar.</summary>
    public string Display => Insert.Trim();
}

/// <summary>Una acción lista para mostrar/ejecutar. <see cref="IsExtra"/> = agregada por la UI (ej. Anclar).</summary>
public sealed class ActionVm : SelectableVm
{
    public ActionVm(string? resultId, string? section, string title, string? chip, Func<ActionContext, Task> execute,
        bool destructive = false, bool isExtra = false, Shortcut? shortcut = null, int group = 0,
        AfterAction after = AfterAction.Hide, InlineEdit? edit = null, bool secondary = false)
    {
        Group = group;
        After = after;
        Edit = edit;
        Secondary = secondary;
        ResultId = resultId;
        Section = section;
        Title = title;
        Chip = chip;
        Execute = execute;
        Destructive = destructive;
        IsExtra = isExtra;
        if (shortcut is not null && TryConvert(shortcut, out var k, out var m))
        {
            Key = k;
            Mods = m;
        }
    }

    public static string ConfirmText => L.T("Presioná Enter de nuevo para confirmar", "Press Enter again to confirm");

    private bool _isConfirming;

    public string? ResultId { get; }
    public string? Section { get; }
    public string Title { get; }

    /// <summary>Grupo del panel (una línea fina separa un grupo del siguiente).</summary>
    public int Group { get; }

    /// <summary>Qué hace la launcher al ejecutarla (ocultarse, quedarse, volver a buscar).</summary>
    public AfterAction After { get; }

    /// <summary>Cambiar nombre: el panel pasa al modo de edición en vez de ejecutar.</summary>
    public InlineEdit? Edit { get; }

    /// <summary>La acción de Ctrl+Enter.</summary>
    public bool Secondary { get; }

    private bool _startsGroup;

    /// <summary>Va una línea separadora arriba (primera de su grupo en la lista que se muestra, no la primera de todas).</summary>
    public bool StartsGroup
    {
        get => _startsGroup;
        set => SetProperty(ref _startsGroup, value);
    }

    /// <summary>Acción destructiva a la espera de la segunda confirmación (3 s).</summary>
    public bool IsConfirming
    {
        get => _isConfirming;
        set
        {
            if (SetProperty(ref _isConfirming, value)) OnPropertyChanged(nameof(DisplayTitle));
        }
    }

    public string DisplayTitle => _isConfirming ? ConfirmText : Title;
    public string? Chip { get; }
    public Func<ActionContext, Task> Execute { get; }
    public bool Destructive { get; }
    public bool IsExtra { get; }
    public Key? Key { get; }
    public ModifierKeys Mods { get; }

    /// <summary>Shortcut de Core → tecla y modificadores de WPF.</summary>
    public static bool TryConvert(Shortcut shortcut, out Key key, out ModifierKeys mods)
    {
        mods = (shortcut.Ctrl ? ModifierKeys.Control : 0) | (shortcut.Shift ? ModifierKeys.Shift : 0) | (shortcut.Alt ? ModifierKeys.Alt : 0);
        return TryParseKey(shortcut.Key, out key);
    }

    private static bool TryParseKey(string s, out Key key)
    {
        if (s.Equals("Return", StringComparison.OrdinalIgnoreCase)) s = "Enter";
        if (s.Equals("Backspace", StringComparison.OrdinalIgnoreCase)) s = "Back";
        if (s.Length == 1 && char.IsDigit(s[0])) s = "D" + s;
        return Enum.TryParse(s, true, out key);
    }

    public static string? FormatShortcut(Shortcut? s)
    {
        if (s is null) return null;
        var parts = new List<string>(4);
        if (s.Ctrl) parts.Add("Ctrl");
        if (s.Shift) parts.Add("Shift");
        if (s.Alt) parts.Add("Alt");
        parts.Add(s.Key.ToUpperInvariant() switch
        {
            "ENTER" => "↵",
            "BACKSPACE" or "BACK" => "⌫",
            "DELETE" => L.T("Supr", "Del"),
            "TAB" => "Tab",
            "OEMCOMMA" => ",",
            "OEMPERIOD" => ".",
            "OEMMINUS" => "-",
            "OEMPLUS" => "+",
            var k => k,
        });
        return string.Join(" ", parts);
    }
}

public abstract class ResultRowVm : SelectableVm;

public sealed class HeaderRowVm(string text) : ResultRowVm
{
    public string Text { get; } = text;
}

public class ItemRowVm : ResultRowVm
{
    private IReadOnlyList<ActionVm>? _actions;
    private Func<ItemRowVm, IReadOnlyList<ActionVm>>? _actionsFactory;

    public ItemRowVm(SearchResult result, IReadOnlyList<ActionVm> actions)
    {
        Result = result;
        _actions = actions;
        Tag = TagFor(result);
    }

    /// <summary>Acciones perezosas (exploración de carpetas: miles de filas, solo la seleccionada las necesita).</summary>
    public ItemRowVm(SearchResult result, Func<ItemRowVm, IReadOnlyList<ActionVm>> actionsFactory)
    {
        Result = result;
        _actionsFactory = actionsFactory;
        Tag = TagFor(result);
    }

    public SearchResult Result { get; }
    public IReadOnlyList<ActionVm> Actions
    {
        get
        {
            if (_actions is null)
            {
                _actions = _actionsFactory!(this);
                _actionsFactory = null;
            }
            return _actions;
        }
    }
    public string Title => Result.Title;
    public string? Subtitle => Result.Subtitle;
    public IconRef Icon => Result.Icon;
    public string Tag { get; }

    private bool _isConfirming;

    /// <summary>Una acción destructiva de esta fila espera la segunda confirmación.</summary>
    public bool IsConfirming
    {
        get => _isConfirming;
        set
        {
            if (SetProperty(ref _isConfirming, value)) OnPropertyChanged(nameof(DisplaySubtitle));
        }
    }

    public string? DisplaySubtitle => _isConfirming ? ActionVm.ConfirmText : Subtitle;

    private static string TagFor(SearchResult r)
    {
        if (r.FolderPath is not null) return L.T("Carpeta", "Folder");
        string id = r.Id;
        if (id.StartsWith("app:", StringComparison.Ordinal)) return "App";
        if (id.StartsWith("file:", StringComparison.Ordinal)) return L.T("Archivo", "File");
        if (id.StartsWith("cmd:", StringComparison.Ordinal)) return L.T("Comando", "Command");
        if (id.StartsWith("web:", StringComparison.Ordinal)) return "Web";
        if (id.StartsWith("win:", StringComparison.Ordinal)) return L.T("Ventana", "Window");
        if (id.StartsWith("clip:", StringComparison.Ordinal)) return L.T("Portapapeles", "Clipboard");
        if (id.StartsWith("snip:", StringComparison.Ordinal)) return "Snippet";
        string s = r.Section;
        if (s == ZeroStart.Core.Apps.AppsProvider.SectionName) return "App";
        if (s == ZeroStart.Core.Files.FilesProvider.SectionName) return L.T("Archivo", "File");
        if (s == ZeroStart.Core.Commands.SystemCommandsProvider.SectionName) return L.T("Comando", "Command");
        if (s == ZeroStart.Core.Web.WebSearchProvider.SectionName) return "Web";
        if (s == ZeroStart.Core.Windows.WindowsProvider.SectionName) return L.T("Ventana", "Window");
        if (s == ZeroStart.Core.Clipboard.ClipboardProvider.SectionName) return L.T("Portapapeles", "Clipboard");
        if (s == ZeroStart.Core.Snippets.SnippetsProvider.SectionName) return "Snippet";
        return s;
    }
}

/// <summary>Resultado de la calculadora: tarjeta destacada (Title = resultado, Subtitle = expresión).</summary>
public sealed class CalcRowVm(SearchResult result, IReadOnlyList<ActionVm> actions) : ItemRowVm(result, actions);

public static class RelativeTime
{
    public static string Format(DateTimeOffset at, DateTimeOffset now)
    {
        var d = now - at;
        if (d < TimeSpan.FromMinutes(1)) return L.T("ahora", "just now");
        if (d < TimeSpan.FromHours(1)) return L.T($"hace {(int)d.TotalMinutes} min", $"{(int)d.TotalMinutes} min ago");
        if (d < TimeSpan.FromHours(24)) return L.T($"hace {(int)d.TotalHours} h", $"{(int)d.TotalHours} h ago");
        if (d < TimeSpan.FromHours(48)) return L.T("ayer", "yesterday");
        return L.T($"hace {(int)d.TotalDays} d", $"{(int)d.TotalDays} d ago");
    }
}
