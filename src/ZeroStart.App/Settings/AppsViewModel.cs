using ZeroStart.Core.Localization;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using ZeroStart.Core.Apps;
using ZeroStart.Core.Search;
using ZeroStart.Core.Settings;

namespace ZeroStart.App.Settings;

public sealed partial class CategoryRowVm : ObservableObject
{
    public CategoryRowVm(string name, int count, bool hidden)
    {
        Name = name;
        Glyph = Categories.GlyphFor(name);
        CountText = count == 1 ? "1 app" : $"{count} apps";
        IsHidden = hidden;
    }

    public string Name { get; }
    public string DisplayName => Categories.DisplayName(Name);
    public string Glyph { get; }
    public string CountText { get; }
    public bool IsHidden { get; }
    public string EyeGlyph => IsHidden ? "" : "";
    public string EyeTip => IsHidden ? L.T("Mostrar en el Inicio", "Show on Home") : L.T("Ocultar del Inicio", "Hide from Home");
    public double NameOpacity => IsHidden ? 0.5 : 1;

    [ObservableProperty] private bool _isSelected;
    [ObservableProperty] private bool _isDropTarget;
}

public sealed record AppRowVm(string Id, string Name, IconRef Icon, string DefaultCategory, string Category, bool IsMoved);

/// <summary>Estado de "Apps y categorías": categorías en orden efectivo, apps de la seleccionada, y las ediciones (→ SettingsStore).</summary>
public sealed partial class AppsViewModel : ObservableObject
{
    private readonly SettingsContext _ctx;
    private List<AppEntry> _all = [];

    public AppsViewModel(SettingsContext ctx) => _ctx = ctx;

    [ObservableProperty] private IReadOnlyList<CategoryRowVm> _categories = [];
    [ObservableProperty] private CategoryRowVm? _selectedCategory;
    [ObservableProperty] private string _search = "";
    [ObservableProperty] private IReadOnlyList<AppRowVm> _apps = [];
    [ObservableProperty] private AppRowVm? _selectedApp;
    [ObservableProperty] private bool _hasApps;

    /// <summary>Nombres de las categorías en el orden efectivo (para el menú "Mover a").</summary>
    public IReadOnlyList<string> CategoryNames => Categories.Select(c => c.Name).ToList();

    partial void OnSelectedCategoryChanged(CategoryRowVm? oldValue, CategoryRowVm? newValue)
    {
        if (oldValue is not null) oldValue.IsSelected = false;
        if (newValue is not null) newValue.IsSelected = true;
        RebuildApps();
    }

    partial void OnSearchChanged(string value) => RebuildApps();

    public void Refresh()
    {
        var s = _ctx.Current;
        _all = _ctx.Catalog.Apps.ToList();
        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var a in _all)
        {
            string c = Effective(a, s);
            counts[c] = counts.GetValueOrDefault(c) + 1;
        }
        string? keep = SelectedCategory?.Name;
        var rows = CategoryOrdering.Effective(s.CategoryOrder, counts.Keys)
            .Select(n => new CategoryRowVm(n, counts.GetValueOrDefault(n), CategoryOrdering.IsHidden(s.HiddenCategories, n)))
            .ToList();
        Categories = rows;
        OnPropertyChanged(nameof(CategoryNames));
        SelectedCategory = rows.FirstOrDefault(r => string.Equals(r.Name, keep, StringComparison.OrdinalIgnoreCase)) ?? rows.FirstOrDefault();
        RebuildApps();
    }

    private static string Effective(AppEntry a, AppSettings s) =>
        s.CategoryOverrides.TryGetValue(a.Id, out var c) && !string.IsNullOrWhiteSpace(c) ? c : a.Category;

    private void RebuildApps()
    {
        var s = _ctx.Current;
        string? cat = SelectedCategory?.Name;
        string q = Search.Trim();
        string? keepId = SelectedApp?.Id;
        var list = new List<AppRowVm>();
        foreach (var a in _all.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            string c = Effective(a, s);
            if (cat is null || !string.Equals(c, cat, StringComparison.OrdinalIgnoreCase)) continue;
            if (q.Length > 0 && a.Name.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) < 0) continue;
            list.Add(new AppRowVm(a.Id, a.Name, a.Icon, a.Category, c, s.CategoryOverrides.ContainsKey(a.Id)));
        }
        Apps = list;
        HasApps = list.Count > 0;
        SelectedApp = keepId is null ? null : list.FirstOrDefault(r => r.Id == keepId);
    }

    /// <summary>Selecciona la categoría efectiva de la app y la app misma. Devuelve la fila o null si no existe.</summary>
    public AppRowVm? SelectApp(string appId)
    {
        var app = _all.FirstOrDefault(a => a.Id == appId);
        if (app is null) return null;
        string c = Effective(app, _ctx.Current);
        Search = "";
        SelectedCategory = Categories.FirstOrDefault(r => string.Equals(r.Name, c, StringComparison.OrdinalIgnoreCase)) ?? SelectedCategory;
        SelectedApp = Apps.FirstOrDefault(r => r.Id == appId);
        return SelectedApp;
    }

    public void MoveSelectedCategory(int delta)
    {
        if (SelectedCategory is not { } sel) return;
        var next = CategoryOrdering.Move(CategoryNames, sel.Name, delta);
        _ctx.Update(s => s with { CategoryOrder = next });
    }

    public void ToggleHidden(CategoryRowVm row)
    {
        bool hide = !row.IsHidden;
        _ctx.Update(s => s with { HiddenCategories = CategoryOrdering.SetHidden(s.HiddenCategories, row.Name, hide) });
    }

    public void MoveApp(string appId, string category)
    {
        var app = _all.FirstOrDefault(a => a.Id == appId);
        if (app is null) return;
        _ctx.Update(s => s with { CategoryOverrides = CategoryOrdering.SetOverride(s.CategoryOverrides, appId, category, app.Category) });
    }

    public void ResetApp(string appId) =>
        _ctx.Update(s => s with { CategoryOverrides = CategoryOrdering.ResetOverride(s.CategoryOverrides, appId) });
}
