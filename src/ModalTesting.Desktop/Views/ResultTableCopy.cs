using System.Runtime.InteropServices;
using System.ComponentModel;
using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;

namespace ModalTesting.Desktop.Views;

internal static class ResultTableCopy
{
    public static void Enable(DataGrid grid, Action<string> status)
    {
        grid.SelectedCellsChanged += (_, _) => status("");
        grid.CommandBindings.Add(new CommandBinding(ApplicationCommands.Copy, (_, e) =>
        {
            try { var text = SelectedText(grid); if (text.Length > 0) { Clipboard.SetDataObject(text, true); status("已复制所选单元格（含表头）。"); } }
            catch (ExternalException) { status("剪贴板暂时不可用，请重试复制。"); }
            e.Handled = true;
        }, (_, e) => { e.CanExecute = grid.SelectedCells.Count > 0; e.Handled = true; }));
    }
    // Used both by Ctrl+C and the copy button. Preserve displayed row/column order and full numeric precision.
    internal static string SelectedText(DataGrid grid)
    {
        var cells = grid.SelectedCells.Where(c => c.IsValid && c.Column.Visibility == Visibility.Visible).ToHashSet();
        var columns = cells.Select(c => c.Column).Distinct().OrderBy(c => c.DisplayIndex).ToArray();
        if (columns.Length == 0) return "";
        var rows = grid.Items.Cast<object>().Where(item => cells.Any(c => ReferenceEquals(c.Item, item))).ToArray();
        static string Clean(string value) => value.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
        var text = new StringBuilder().AppendLine(string.Join('\t', columns.Select(c => Clean(c.Header?.ToString() ?? ""))));
        foreach (var item in rows)
        {
            text.AppendLine(string.Join('\t', columns.Select(column =>
            {
                if (!cells.Any(c => ReferenceEquals(c.Item, item) && ReferenceEquals(c.Column, column)) || column is not DataGridBoundColumn bound) return "";
                if ((bound.ClipboardContentBinding ?? bound.Binding) is not Binding binding) return "";
                object? value = item;
                foreach (var name in binding.Path.Path.Split('.')) value = value is null ? null : TypeDescriptor.GetProperties(value)[name]?.GetValue(value);
                return Clean(value switch { null => "", double number => number.ToString("R", CultureInfo.InvariantCulture),
                    float number => number.ToString("R", CultureInfo.InvariantCulture), IFormattable number => number.ToString(null, CultureInfo.InvariantCulture), _ => value.ToString() ?? "" });
            })));
        }
        return text.ToString();
    }
}
