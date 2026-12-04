using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Exports;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Theory][InlineData(0, false)][InlineData(1, false)][InlineData(2, false)]
    [InlineData(0, true)][InlineData(1, true)][InlineData(2, true)]
    public Task CmpReferenceTablesUseConsistentCopySortAndModeFocus(int tabIndex, bool imperial) => OnDispatcher(async () =>
    {
        using var files = new Files(); var hardware = new NoHardware(); var vm = new MainWindowViewModel(hardware);
        var view = new ModalParametersView();
        var window = new Window { Content = view, DataContext = vm, Width = 760, Height = 600,
            Left = -10000, Top = -10000, WindowStyle = WindowStyle.None, ShowInTaskbar = false, ShowActivated = false };
        try
        {
            await new ProjectStore().SaveFileAsync(files.Path("input.mtproj"), ModalPlotFixture.Create(0));
            Assert.True(await vm.OpenProjectAsync(files.Path("input.mtproj")), vm.ErrorMessage);
            using var viewer = new SingleComparisonModel(vm); Assert.True(viewer.PrepareExport());
            vm.SelectedExportContentKind = ExportContent.DynamicsParameters;
            Assert.True(await vm.ExportResultsAsync(files.Path("before.csv")), vm.ErrorMessage);
            var analysis = vm.AdvancedModal;
            await File.WriteAllTextAsync(files.Path("reference.cmp"), CmpTableFixture.Text(imperial));
            await vm.ImportCmpAsync(files.Path("reference.cmp"), _ => null); Assert.False(vm.HasError, vm.ErrorMessage);
            window.Show(); await Idle();
            var tabs = SortChildren(view).OfType<TabControl>().Single(); tabs.SelectedIndex = tabIndex; await Idle();
            var table = SortChildren(view).OfType<DataGrid>().Single();
            Assert.Equal(DataGridSelectionUnit.Cell, table.SelectionUnit);
            Assert.Equal(DataGridSelectionMode.Extended, table.SelectionMode);
            Assert.True(table.CanUserSortColumns);
            var rows = table.Items.Cast<object>().ToArray();
            foreach (var row in rows) foreach (var column in table.Columns) table.SelectedCells.Add(new(row, column));
            var text = ResultTableCopy.SelectedText(table);
            Assert.Contains(tabIndex == 0 ? vm.ModalRows[0].Si.Mass!.Value.ToString("R", CultureInfo.InvariantCulture) :
                tabIndex == 1 ? "1.23456789012345" : "-0.234567890123456", text);
            Assert.DoesNotContain("—", text);
            table.Columns[0].DisplayIndex = table.Columns.Count - 1;
            Assert.EndsWith(table.Columns[0].Header!.ToString(), ResultTableCopy.SelectedText(table).Split(Environment.NewLine)[0]);
            table.Columns[0].DisplayIndex = 0;
            var header = SortChildren(table).OfType<DataGridColumnHeader>().Single(h => h.Column == table.Columns[0]);
            var click = typeof(DataGridColumnHeader).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic)!;
            click.Invoke(header, null); await Idle(); click.Invoke(header, null); await Idle();
            Assert.Equal(ListSortDirection.Descending, table.Columns[0].SortDirection);
            Assert.Same(rows[^1], table.Items[0]);
            Assert.Equal(rows.Length * table.Columns.Count, table.SelectedCells.Count);
            if (tabIndex != 2)
            {
                var other = (DataGrid)view.FindName(tabIndex == 0 ? "OriginalParameters" : "SiParameters");
                Assert.Empty(other.Items.SortDescriptions);
                Assert.Equal([1, 2], other.Items.Cast<ModalParameterRow>().Select(row => row.Number));
                table.CurrentCell = new(vm.ModalRows[1], table.Columns[1]); await Idle();
                Assert.Same(vm.ModalRows[1], vm.SelectedMode); Assert.Equal(-1, vm.ShapeRows[0].Coefficient);
                tabs.SelectedIndex = 2; await Idle();
                SortChildren(view).OfType<ComboBox>().Single().SelectedItem = vm.ModalRows[0]; await Idle();
                tabs.SelectedIndex = tabIndex; await Idle();
                Assert.Same(vm.ModalRows[0], table.CurrentCell.Item);
            }
            else
            {
                vm.SelectedMode = vm.ModalRows[1]; await Idle();
                Assert.Empty(table.SelectedCells);
                Assert.Equal(3, ((ModalShapeRow)table.Items[0]).PointNumber);
            }
            var mode = vm.SelectedMode!.Number;
            Assert.True(await vm.SaveProjectAsync(files.Path("saved.mtproj")), vm.ErrorMessage);
            Assert.True(await vm.OpenProjectAsync(files.Path("saved.mtproj")), vm.ErrorMessage); await Idle();
            Assert.Equal(mode, vm.SelectedMode!.Number);
            Assert.Equal(ListSortDirection.Descending, table.Columns[0].SortDirection);
            Assert.Empty(table.SelectedCells);
            Assert.False(vm.IsDirty);
            Assert.True(viewer.PrepareExport()); vm.SelectedExportContentKind = ExportContent.DynamicsParameters;
            Assert.True(await vm.ExportResultsAsync(files.Path("after.csv")), vm.ErrorMessage);
            Assert.Equal(await File.ReadAllTextAsync(files.Path("before.csv")), await File.ReadAllTextAsync(files.Path("after.csv")));
            Assert.Equal(analysis!.CurrentParameters, vm.AdvancedModal!.CurrentParameters);
            vm.NewProject(); await Idle();
            Assert.Empty(table.Items); Assert.Empty(table.SelectedCells); Assert.False(vm.HasModalData);
            Assert.Equal(0, hardware.OpenCalls);
        }
        finally { window.DataContext = null; window.Close(); vm.DisposeSignals(); }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout(); }
    });
}
