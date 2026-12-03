using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace ZeroStart.App.Settings;

internal static class SettingsUi
{
    /// <summary>Si la lista interna no puede seguir scrolleando, la rueda sube al ScrollViewer de la página.</summary>
    public static void ForwardWheel(ListBox list)
    {
        list.PreviewMouseWheel += (s, e) =>
        {
            var sv = FindScrollViewer(list);
            bool atEdge = sv is null || sv.ScrollableHeight <= 0
                || (e.Delta > 0 && sv.VerticalOffset <= 0) || (e.Delta < 0 && sv.VerticalOffset >= sv.ScrollableHeight);
            if (!atEdge || list.Parent is not UIElement parent) return;
            e.Handled = true;
            parent.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
            {
                RoutedEvent = UIElement.MouseWheelEvent, Source = list,
            });
        };
    }

    private static ScrollViewer? FindScrollViewer(DependencyObject root)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var c = VisualTreeHelper.GetChild(root, i);
            if (c is ScrollViewer sv) return sv;
            if (FindScrollViewer(c) is { } r) return r;
        }
        return null;
    }
}
