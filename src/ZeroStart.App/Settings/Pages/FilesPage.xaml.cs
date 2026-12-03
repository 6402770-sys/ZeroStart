using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using ZeroStart.Core.Files;

namespace ZeroStart.App.Settings.Pages;

public partial class FilesPage : Page
{
    private readonly SettingsContext _ctx;
    private int _statusPending;

    public FilesPage(SettingsContext ctx)
    {
        _ctx = ctx;
        InitializeComponent();
        Folders.Display = Environment.ExpandEnvironmentVariables;
        Folders.SetItems(ctx.Current.Files.IndexedFolders);
        Exclusions.SetItems(ctx.Current.Files.Exclusions);
        Folders.ItemsChanged += items => _ctx.Update(s => s with { Files = s.Files with { IndexedFolders = items } });
        Exclusions.ItemsChanged += items => _ctx.Update(s => s with { Files = s.Files with { Exclusions = items } });
        // El estado solo se escucha mientras la página está visible.
        Loaded += (_, _) => { _ctx.Indexer.StatusChanged += OnStatus; ShowStatus(_ctx.Indexer.Status); };
        Unloaded += (_, _) => _ctx.Indexer.StatusChanged -= OnStatus;
    }

    private void Rescan_Click(object sender, RoutedEventArgs e)
    {
        _ctx.Indexer.Rescan();
        ShowStatus(_ctx.Indexer.Status);
    }

    // Corre en el hilo del indexador: se agrupa en una sola actualización de UI pendiente.
    private void OnStatus(IndexStatus _)
    {
        if (Interlocked.Exchange(ref _statusPending, 1) == 1) return;
        Dispatcher.BeginInvoke(() =>
        {
            Interlocked.Exchange(ref _statusPending, 0);
            ShowStatus(_ctx.Indexer.Status);
        });
    }

    private void ShowStatus(IndexStatus st)
    {
        string n = st.IndexedCount.ToString("N0", CultureInfo.CurrentCulture);
        StatusText.Text = st.State switch
        {
            IndexerState.Scanning => $"Indexando… {n} archivos",
            IndexerState.Paused => $"En pausa · {n} archivos",
            _ => $"Listo · {n} archivos",
        };
    }
}
