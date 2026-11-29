using System.Windows;
using System.Windows.Controls;

namespace ModalTesting.Desktop.Views;

internal static class ResultTableFocus
{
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
    }
}
