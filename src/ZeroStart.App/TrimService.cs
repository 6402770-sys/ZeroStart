using System.Windows;
using System.Windows.Threading;
using ZeroStart.Platform.Memory;

namespace ZeroStart.App;

/// <summary>Un solo disparo 30 s después de ocultar el launcher: GC compactante + recorte del working set.</summary>
public sealed class TrimService
{
    private readonly DispatcherTimer _timer;

    public TrimService(LauncherWindow window)
    {
        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(30) };
        _timer.Tick += OnTick;
        window.IsVisibleChanged += OnVisibleChanged;
        _timer.Start(); // la ventana nace oculta
    }

    private void OnVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if ((bool)e.NewValue) _timer.Stop();
        else { _timer.Stop(); _timer.Start(); }
    }

    private void OnTick(object? sender, EventArgs e)
    {
        _timer.Stop();
        GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        WorkingSet.Trim();
    }
}
