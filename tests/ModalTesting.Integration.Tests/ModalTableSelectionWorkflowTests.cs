using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.Views;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Fact]
    public Task SparseCopySelectionFollowsSortedDataAndDoesNotLeakIntoAnotherInput() => OnDispatcher(async () =>
    {
        var rows = Enumerable.Range(1, 24).Select(i => new CommonModalParameter(i, $"mode-{i}", 100 - i / 3d, .0123456789 + i * .001)).ToArray();
        var table = new DataGrid { AutoGenerateColumns = false, CanUserAddRows = false, IsReadOnly = true,
            SelectionUnit = DataGridSelectionUnit.Cell, SelectionMode = DataGridSelectionMode.Extended, RowHeight = 36 };
        foreach (var name in new[] { "Number", "FrequencyHz", "DampingPercent" })
            table.Columns.Add(new DataGridTextColumn { Header = name, Binding = new Binding(name), Width = 100 });
        var sort = ResultTableSort.Enable(table); var status = "";
        ResultTableCopy.Enable(table, text => status = text);
        table.SetBinding(ItemsControl.ItemsSourceProperty, new Binding { Source = rows, NotifyOnTargetUpdated = true });
        var window = new Window { Content = table, Width = 500, Height = 260, Left = -10000, Top = -10000,
            WindowStyle = WindowStyle.None, ShowInTaskbar = false, ShowActivated = false };
        try
        {
            window.Show(); await Idle();
            Assert.Null(table.ItemContainerGenerator.ContainerFromItem(rows[^1]));
            (CommonModalParameter Row, DataGridColumn Column)[] cells = [(rows[0], table.Columns[0]), (rows[0], table.Columns[1]),
                (rows[^1], table.Columns[1]), (rows[^2], table.Columns[2])];
            foreach (var (row, column) in cells) table.SelectedCells.Add(new(row, column));
            // Seed only the UI message; this test never invokes the clipboard command.
            status = "已复制所选单元格（含表头）。";
            sort.Sort(table.Columns[1], false); sort.Sort(table.Columns[2], true); await Idle(); Check();
            Assert.Empty(status); Assert.True(ApplicationCommands.Copy.CanExecute(null, table));
            table.Columns[1].DisplayIndex = 2;
            sort.Sort(table.Columns[1], false); await Idle(); Check();
            table.Columns[2].Visibility = Visibility.Collapsed;
            sort.Sort(table.Columns[1], false); await Idle(); Check();
            table.SelectedCells.Clear(); sort.Sort(table.Columns[1], false); await Idle();
            Assert.Empty(table.SelectedCells); Assert.Empty(ResultTableCopy.SelectedText(table));
            Assert.False(ApplicationCommands.Copy.CanExecute(null, table));
            table.SelectedCells.Add(new(rows[0], table.Columns[1]));
            // Even equal-valued new records are a different input, not a continuation of the copy selection.
            table.SetBinding(ItemsControl.ItemsSourceProperty, new Binding { Source = rows.Select(r => r with { }).ToArray(), NotifyOnTargetUpdated = true });
            await Idle(); sort.Sort(table.Columns[1], false); await Idle();
            Assert.Empty(table.SelectedCells); Assert.Empty(ResultTableCopy.SelectedText(table));
            Assert.False(table.IsKeyboardFocusWithin);

            void Check()
            {
                var wanted = cells.Where(c => c.Column.Visibility == Visibility.Visible).ToArray();
                Assert.Equal(wanted.Length, table.SelectedCells.Count);
                foreach (var (row, column) in wanted)
                    Assert.Contains(table.SelectedCells, c => ReferenceEquals(c.Item, row) && ReferenceEquals(c.Column, column));
                var columns = wanted.Select(c => c.Column).Distinct().OrderBy(c => c.DisplayIndex).ToArray();
                var expected = new List<string> { string.Join('\t', columns.Select(c => c.Header)) };
                foreach (CommonModalParameter row in table.Items)
                    if (wanted.Any(c => ReferenceEquals(c.Row, row)))
                        expected.Add(string.Join('\t', columns.Select(column => !wanted.Contains((row, column)) ? "" :
                            column == table.Columns[0] ? row.Number.ToString(CultureInfo.InvariantCulture) :
                            (column == table.Columns[1] ? row.FrequencyHz : row.DampingPercent).ToString("R", CultureInfo.InvariantCulture))));
                Assert.Equal(string.Join(Environment.NewLine, expected) + Environment.NewLine, ResultTableCopy.SelectedText(table));
            }
        }
        finally { window.Close(); }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout(); }
    });
}
