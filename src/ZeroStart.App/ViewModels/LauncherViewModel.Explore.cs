using ZeroStart.Core.Localization;
using CommunityToolkit.Mvvm.ComponentModel;
using ZeroStart.Core.Files;
using ZeroStart.Core.Search;

namespace ZeroStart.App.ViewModels;

/// <summary>
/// Modo exploración (F5d): si el texto es una ruta de carpeta (<see cref="ExplorePath"/>), la launcher lista su contenido en vez
/// de buscar. La enumeración corre en el pool, se cancela al cambiar el texto y se cachea solo la carpeta actual (se libera al salir
/// del modo o al ocultar). Sin watchers ni timers.
/// </summary>
public sealed partial class LauncherViewModel
{
    private static string DefaultNoResultsText => L.T("Sin resultados", "No results");

    /// <summary>La launcher está explorando una carpeta (el texto es una ruta).</summary>
    [ObservableProperty] private bool _isExploring;

    /// <summary>Mensaje del estado vacío: "Sin resultados" o el error/aviso de la carpeta explorada.</summary>
    [ObservableProperty] private string _noResultsText = DefaultNoResultsText;

    /// <summary>Glifo de la caja de búsqueda: lupa, o carpeta (E8B7) mientras se explora.</summary>
    public string SearchGlyph => IsExploring ? "" : "";

    partial void OnIsExploringChanged(bool value)
    {
        OnPropertyChanged(nameof(SearchGlyph));
        OnPropertyChanged(nameof(HintsText));
    }

    /// <summary>La ventana mueve el cursor de la caja al final (el texto cambió por código).</summary>
    public event Action? CaretToEndRequested;

    private sealed record PendingLoad(string Folder, Task<FolderContents> Task, CancellationTokenSource Cts);

    private FolderContents? _folder; // caché de la carpeta actual
    private PendingLoad? _load;

    private static bool SameFolder(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <summary>Suelta la caché y cancela la enumeración en curso (al salir del modo o al ocultar).</summary>
    private void ReleaseExplore()
    {
        _load?.Cts.Cancel();
        _load = null;
        _folder = null;
    }

    private async Task<FolderContents> GetFolderAsync(string folder)
    {
        if (_folder is { } cached)
        {
            if (SameFolder(cached.Folder, folder)) return cached;
            _folder = null; // solo se guarda la carpeta actual
        }
        var pending = _load;
        if (pending is null || !SameFolder(pending.Folder, folder))
        {
            pending?.Cts.Cancel();
            var cts = new CancellationTokenSource();
            pending = _load = new PendingLoad(folder, Task.Run(() => FolderListing.Load(folder, cts.Token)), cts);
        }
        var contents = await pending.Task;
        if (ReferenceEquals(_load, pending))
        {
            _load = null;
            _folder = contents;
        }
        return contents;
    }

    private async Task ExploreAsync(ExploreTarget target, CancellationToken ct)
    {
        try
        {
            await Task.Delay(DebounceMs, ct);
            long t0 = PerfLog.Enabled ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
            var contents = await GetFolderAsync(target.Folder);
            ct.ThrowIfCancellationRequested();
            long t1 = PerfLog.Enabled ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
            var (rows, message) = await Task.Run(() => BuildExploreRows(target, contents, ct), ct);
            ct.ThrowIfCancellationRequested();

            NoResultsText = message ?? DefaultNoResultsText;
            ResultRows = rows;
            HasNoResults = rows.Count == 0;
            SelectedItem = null;
            foreach (var r in rows)
                if (r is ItemRowVm item) { Select(item); break; }
            if (PerfLog.Enabled)
                PerfLog.Write($"explore \"{target.Folder}\" filter=\"{target.Filter}\" rows={rows.Count} total={contents.Total} load={System.Diagnostics.Stopwatch.GetElapsedTime(t0, t1).TotalMilliseconds:F1} ms build+apply={System.Diagnostics.Stopwatch.GetElapsedTime(t1).TotalMilliseconds:F1} ms");
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine("Explore: " + ex);
        }
    }

    private (List<ResultRowVm> Rows, string? Message) BuildExploreRows(ExploreTarget target, FolderContents contents, CancellationToken ct)
    {
        if (FolderListing.EmptyMessage(contents) is { } message) return ([], message);
        var entries = FolderListing.Filter(contents, target.Filter, ct);
        if (entries.Count == 0) return ([], DefaultNoResultsText);

        var rows = new List<ResultRowVm>(entries.Count + 1) { new HeaderRowVm(FolderListing.Header(target.Folder, entries.Count, contents)) };
        DateTime now = DateTime.UtcNow;
        Func<ItemRowVm, IReadOnlyList<ActionVm>> actions = ExploreActions; // un solo delegate para todas las filas
        for (int i = 0; i < entries.Count; i++)
        {
            if ((i & 255) == 0) ct.ThrowIfCancellationRequested();
            var e = entries[i];
            string path = contents.PathOf(e);
            var result = new SearchResult(FilesProvider.IdPrefix + path, e.Name, FolderListing.Subtitle(e, now), IconRef.FromPath(path),
                FilesProvider.SectionName, 1.0, [])
            {
                FolderPath = e.IsDir ? path : null,
            };
            rows.Add(new ItemRowVm(result, actions));
        }
        return (rows, null);
    }

    /// <summary>Acciones de una fila explorada (se arman al seleccionarla): las de archivo o carpeta de F5c.</summary>
    private IReadOnlyList<ActionVm> ExploreActions(ItemRowVm row)
    {
        var r = row.Result;
        bool isDir = r.FolderPath is not null;
        string path = r.FolderPath ?? r.Id[FilesProvider.IdPrefix.Length..];
        return BuildActions(r with { Actions = _fileActions.Build(path, isDir) }, inExplore: true);
    }

    // --- Entrar y subir ------------------------------------------------------------------------------------------

    /// <summary>IActionHost: el texto pasa a ser la ruta de la carpeta con barra final y el cursor va al final.</summary>
    public void ExploreFolder(string folder)
    {
        void Do()
        {
            if (!_shown) return;
            if (IsPanelOpen) ClosePanel(); // desde el panel de acciones: se vuelve a la lista
            Text = ExplorePath.TextFor(folder);
            CaretToEndRequested?.Invoke();
        }
        if (_ui is null || SynchronizationContext.Current == _ui) Do();
        else _ui.Post(_ => Do(), null);
    }

    /// <summary>Tab o → sobre un resultado que es carpeta: entra. False si lo seleccionado no es una carpeta.</summary>
    public bool TryEnterSelectedFolder()
    {
        if (!IsResultsMode || IsPanelOpen || SelectedItem?.Result.FolderPath is not { } folder) return false;
        ExploreFolder(folder);
        return true;
    }

    /// <summary>Enter en la exploración: sobre una carpeta entra (sobre un archivo lo abre la acción por defecto).</summary>
    private bool TryEnterFolderOnEnter() => IsExploring && TryEnterSelectedFolder();

    /// <summary>Retroceso con el texto terminado en barra: sube a la carpeta padre. False si no corresponde (borra texto normal).</summary>
    public bool TryExploreUp()
    {
        if (!IsExploring || IsPanelOpen || ExplorePath.ParentText(Text) is not { } parent) return false;
        Text = parent;
        CaretToEndRequested?.Invoke();
        return true;
    }
}
