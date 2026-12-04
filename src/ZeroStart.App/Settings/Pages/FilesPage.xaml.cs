using ZeroStart.Core.Localization;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ZeroStart.Core.Files;
using ZeroStart.Core.Settings;

namespace ZeroStart.App.Settings.Pages;

public partial class FilesPage : Page
{
    private readonly SettingsContext _ctx;
    private int _statusPending;
    private readonly bool _loading = true;

    public FilesPage(SettingsContext ctx)
    {
        _ctx = ctx;
        InitializeComponent();
        Folders.Display = Environment.ExpandEnvironmentVariables;
        Folders.SetItems(ctx.Current.Files.IndexedFolders);
        Exclusions.SetItems(ctx.Current.Files.Exclusions);
        bool full = ctx.Current.Files.ResolveIndexMode() == IndexModes.Full;
        ModeFull.IsChecked = full;
        ModeLight.IsChecked = !full;
        SystemToggle.IsChecked = ctx.Current.Files.IncludeSystemFolders;
        ShowModeInfo(full);
        _loading = false;
        Folders.ItemsChanged += items => _ctx.Update(s => s with { Files = s.Files with { IndexedFolders = items } });
        Exclusions.ItemsChanged += items => _ctx.Update(s => s with { Files = s.Files with { Exclusions = items } });
        // El estado solo se escucha mientras la página está visible.
        Loaded += (_, _) => { _ctx.Indexer.StatusChanged += OnStatus; ShowStatus(_ctx.Indexer.Status); };
        Unloaded += (_, _) => _ctx.Indexer.StatusChanged -= OnStatus;
    }

    private void Mode_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        bool full = ModeFull.IsChecked == true;
        string v = full ? IndexModes.Full : IndexModes.Light;
        ShowModeInfo(full);
        _ctx.Update(s => s with { Files = s.Files with { IndexMode = v } });
    }

    private void System_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        bool v = SystemToggle.IsChecked == true;
        _ctx.Update(s => s with { Files = s.Files with { IncludeSystemFolders = v } });
    }

    private void ShowModeInfo(bool full)
    {
        FullInfo.IsOpen = full;
        SystemCard.Visibility = full ? Visibility.Visible : Visibility.Collapsed;
        FoldersNote.Visibility = full ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Flechas entre tiles: igual que en Apariencia (mueven el foco y seleccionan).</summary>
    private void Tiles_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        int step = e.Key switch { Key.Right or Key.Down => 1, Key.Left or Key.Up => -1, _ => 0 };
        if (step == 0 || sender is not Panel panel || Keyboard.FocusedElement is not RadioButton current) return;
        var tiles = panel.Children.OfType<RadioButton>().ToList();
        int i = tiles.IndexOf(current);
        if (i < 0) return;
        var next = tiles[(i + step + tiles.Count) % tiles.Count];
        next.Focus();
        next.IsChecked = true;
        e.Handled = true;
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
        string n = st.IndexedCount.ToString("N0", L.Culture);
        StatusText.Text = st.State switch
        {
            IndexerState.Scanning => L.T($"Indexando… {n} archivos", $"Indexing… {n} files"),
            IndexerState.Paused => L.T($"En pausa · {n} archivos", $"Paused · {n} files"),
            _ => L.T($"Listo · {n} archivos", $"Ready · {n} files"),
        };
    }
}
