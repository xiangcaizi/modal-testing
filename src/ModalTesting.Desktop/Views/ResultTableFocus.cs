using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace ModalTesting.Desktop.Views;

internal static class ResultTableFocus
{
    private static readonly DependencyProperty PendingRevealProperty = DependencyProperty.RegisterAttached(
        "PendingReveal", typeof(bool), typeof(ResultTableFocus), new PropertyMetadata(false));

    public static void Enable(DataGrid table)
    {
        var maximumHeight = table.MaxHeight;
        ScrollViewer? viewport = null;
        table.Loaded += (_, _) =>
        {
            if (viewport is not null) viewport.ScrollChanged -= ViewportChanged;
            viewport = null;
            for (var parent = VisualTreeHelper.GetParent(table); parent is not null; parent = VisualTreeHelper.GetParent(parent))
                if (parent is ScrollViewer scroll) { viewport = scroll; break; }
            if (viewport is not null) viewport.ScrollChanged += ViewportChanged;
            FitViewport(); QueueReveal(table);
        };
        table.Unloaded += (_, _) =>
        {
            if (viewport is not null) viewport.ScrollChanged -= ViewportChanged;
            viewport = null;
        };
        table.IsVisibleChanged += (_, _) => { if (table.IsVisible) QueueReveal(table); };
        table.SizeChanged += (_, _) => QueueReveal(table);
        // A linked-viewer selection should scroll the table, not pull the surrounding page away from its plots.
        // Explicit table.BringIntoView() and keyboard navigation still reach the containing scroll viewer.
        table.RequestBringIntoView += (_, e) =>
        {
            if (!table.IsKeyboardFocusWithin && e.TargetObject is DataGridRow or DataGridCell or ScrollViewer) e.Handled = true;
        };
        void ViewportChanged(object sender, ScrollChangedEventArgs e)
        {
            if (ReferenceEquals(e.OriginalSource, viewport) && e.ViewportHeightChange != 0) FitViewport();
        }
        void FitViewport()
        {
            if (double.IsFinite(maximumHeight) && viewport is { ViewportHeight: > 0 } && table.IsLoaded)
                table.SetCurrentValue(FrameworkElement.MaxHeightProperty, Math.Min(maximumHeight, Math.Max(100, viewport.ViewportHeight)));
        }
    }

    // Keep the model's viewed mode and the table's current cell aligned, without changing copy selections.
    public static void Follow(DataGrid table, object? mode)
    {
        var row = mode is null ? null : table.Items.Cast<object>().FirstOrDefault(item => Equals(item, mode));
        if (row is null) { table.CurrentCell = default; return; }
        var column = table.CurrentCell.Column;
        if (column is null || column.Visibility != Visibility.Visible || !table.Columns.Contains(column))
            column = table.Columns.Where(c => c.Visibility == Visibility.Visible).OrderBy(c => c.DisplayIndex).FirstOrDefault();
        if (column is null) return;
        var cell = new DataGridCellInfo(row, column);
        if (!table.CurrentCell.Equals(cell)) table.CurrentCell = cell;
        QueueReveal(table);
    }

    private static void QueueReveal(DataGrid table)
    {
        if (!table.IsLoaded || !table.IsVisible || (bool)table.GetValue(PendingRevealProperty)) return;
        table.SetValue(PendingRevealProperty, true);
        table.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            table.SetValue(PendingRevealProperty, false);
            Reveal(table);
        }));
    }

    private static void Reveal(DataGrid table)
    {
        if (table.IsLoaded && table.IsVisible && table.CurrentCell.IsValid)
            table.ScrollIntoView(table.CurrentCell.Item, table.CurrentCell.Column);
    }
}
