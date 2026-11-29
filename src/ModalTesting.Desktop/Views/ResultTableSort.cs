using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace ModalTesting.Desktop.Views;

internal sealed class ResultTableSort
{
    private readonly DataGrid table;
    private readonly List<(DataGridColumn Column, ListSortDirection Direction)> order = [];

    private ResultTableSort(DataGrid table)
    {
        this.table = table;
        table.Sorting += (_, e) =>
        {
            e.Handled = true;
            Sort(e.Column, (Keyboard.Modifiers & ModifierKeys.Shift) != 0);
        };
        // The binding notification follows WPF's clearing of the old collection view and sort arrows.
        table.TargetUpdated += (_, e) =>
        {
            if (ReferenceEquals(e.TargetObject, table) && e.Property == ItemsControl.ItemsSourceProperty) Restore();
        };
    }

    public static ResultTableSort Enable(DataGrid table) => new(table);

    internal void Sort(DataGridColumn column, bool append)
    {
        if (!table.Items.CanSort || !column.CanUserSort || column.Visibility != Visibility.Visible || string.IsNullOrEmpty(column.SortMemberPath)) return;
        // WPF refresh clears cell selections. Preserve the selected data, not its old row positions.
        // Keep this local to the user's sort action; a new result/input must not inherit the previous selection.
        var selected = table.SelectionUnit == DataGridSelectionUnit.Cell
            ? table.SelectedCells.Select(c => (c.Item, c.Column)).ToArray() : [];
        var direction = column.SortDirection == ListSortDirection.Ascending ? ListSortDirection.Descending : ListSortDirection.Ascending;
        if (!append) order.Clear();
        var index = order.FindIndex(s => s.Column == column);
        if (index < 0) order.Add((column, direction)); else order[index] = (column, direction);
        Restore();
        var rows = new HashSet<object>(table.Items.Cast<object>(), ReferenceEqualityComparer.Instance);
        foreach (var cell in selected)
            if (rows.Contains(cell.Item) && table.Columns.Contains(cell.Column) && cell.Column.Visibility == Visibility.Visible &&
                !table.SelectedCells.Any(c => ReferenceEquals(c.Item, cell.Item) && ReferenceEquals(c.Column, cell.Column)))
                table.SelectedCells.Add(new(cell.Item, cell.Column));
    }

    private void Restore()
    {
        // A detached page temporarily loses its inherited DataContext. Keep its session order.
        if (table.ItemsSource is null) return;
        // An unavailable/hidden column must not silently determine the order of another result.
        order.RemoveAll(s => !table.Columns.Contains(s.Column) || s.Column.Visibility != Visibility.Visible || !s.Column.CanUserSort);
        if (table.Items.Count == 0) order.Clear();
        if (!table.Items.CanSort) return;
        using (table.Items.DeferRefresh())
        {
            table.Items.SortDescriptions.Clear();
            foreach (var column in table.Columns) column.SortDirection = null;
            foreach (var sort in order)
            {
                table.Items.SortDescriptions.Add(new SortDescription(sort.Column.SortMemberPath, sort.Direction));
                sort.Column.SortDirection = sort.Direction;
            }
        }
    }
}
