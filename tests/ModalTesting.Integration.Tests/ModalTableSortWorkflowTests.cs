using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Reflection;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Threading;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Theory][InlineData(1)][InlineData(2)]
    public Task CommonAuxiliarySortsSurviveModeChangesAndHiddenMassStopsSorting(int path) => OnDispatcher(async () =>
    {
        using var files = new Files(); var vm = new MainWindowViewModel(new NoHardware());
        var panel = new CommonCurrentPanel();
        var window = new Window { DataContext = vm, Content = panel, Width = 960, Height = 700,
            Left = -10000, Top = -10000, WindowStyle = WindowStyle.None, ShowInTaskbar = false, ShowActivated = false };
        try
        {
            await new ProjectStore().SaveFileAsync(files.Path("input.mtproj"), ModalPlotFixture.Create(path));
            Assert.True(await vm.OpenProjectAsync(files.Path("input.mtproj")), vm.ErrorMessage);
            if (path == 1) await vm.RefineSharedAsync(SharedRefinementWeighting.EqualChannel); else await vm.FitMatrixDynamicsAsync();
            Assert.False(vm.HasError, vm.ErrorMessage); window.Show(); await Idle();
            var tabs = (TabControl)panel.FindName("ResultTabs");
            var components = (DataGrid)panel.FindName("Components");
            var errors = (DataGrid)panel.FindName("Errors");
            var parameters = (DataGrid)panel.FindName("Parameters");
            tabs.SelectedIndex = 2; await Idle();
            components.SelectedCells.Add(new(components.Items[0], components.Columns[0]));
            components.SelectedCells.Add(new(components.Items[^1], components.Columns[2]));
            var componentCells = components.SelectedCells.Select(c => (c.Item, c.Column)).ToArray();
            await Descending(components, 0);
            Assert.Equal(componentCells.Length, components.SelectedCells.Count);
            Assert.All(componentCells, cell => Assert.Contains(components.SelectedCells,
                c => ReferenceEquals(c.Item, cell.Item) && ReferenceEquals(c.Column, cell.Column)));
            vm.CommonMode = vm.CommonModes.Last(); await Idle();
            Assert.Equal(ListSortDirection.Descending, components.Columns[0].SortDirection);
            Assert.Equal(vm.CommonComponents.Select(c => c.Response).OrderDescending(), components.Items.Cast<CommonModalComponent>().Select(c => c.Response));
            tabs.SelectedIndex = 1; await Idle(); await Descending(errors, 0);
            var channel = vm.CommonChannelId;
            if (path == 2)
            {
                tabs.SelectedIndex = 0; await Idle(); await Descending(parameters, 3);
                Assert.Equal("MassKg", parameters.Items.SortDescriptions.Single().PropertyName);
            }
            vm.SelectCommonResult(CommonModalResultKind.Original); await Idle();
            Assert.Equal(channel, vm.CommonChannelId);
            Assert.Equal(ListSortDirection.Descending, components.Columns[0].SortDirection);
            Assert.Equal(ListSortDirection.Descending, errors.Columns[0].SortDirection);
            Assert.Equal(vm.CommonChannels.Select(c => c.Name).OrderDescending(), errors.Items.Cast<CommonModalChannel>().Select(c => c.Name));
            if (path == 2)
            {
                Assert.Equal(Visibility.Collapsed, parameters.Columns[3].Visibility);
                Assert.Null(parameters.Columns[3].SortDirection); Assert.Empty(parameters.Items.SortDescriptions);
                vm.SelectCommonResult(CommonModalResultKind.RealModal); await Idle();
                Assert.Null(parameters.Columns[3].SortDirection); Assert.Empty(parameters.Items.SortDescriptions);
            }
        }
        finally { window.DataContext = null; window.Close(); vm.DisposeSignals(); }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout(); }
        async Task Descending(DataGrid table, int index)
        {
            table.BringIntoView(); await Idle();
            var header = SortChildren(table).OfType<DataGridColumnHeader>().Single(h => h.Column == table.Columns[index]);
            var click = typeof(DataGridColumnHeader).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic)!;
            click.Invoke(header, null); await Idle(); click.Invoke(header, null); await Idle();
            Assert.Equal(ListSortDirection.Descending, table.Columns[index].SortDirection);
        }
    });

    [Fact]
    public Task MultipleSortKeysRetainPriorityAndPlainClickReplacesThem() => OnDispatcher(async () =>
    {
        var table = new DataGrid { AutoGenerateColumns = false, CanUserAddRows = false, IsReadOnly = true };
        table.Columns.Add(new DataGridTextColumn { Binding = new Binding("FrequencyHz") });
        table.Columns.Add(new DataGridTextColumn { Binding = new Binding("DampingRatio") });
        var sort = ResultTableSort.Enable(table);
        var window = new Window { Content = table, Width = 500, Height = 300, Left = -10000, Top = -10000,
            WindowStyle = WindowStyle.None, ShowInTaskbar = false, ShowActivated = false };
        CommonModalParameter[] rows = [new(1, "a", 30, .02), new(2, "b", 20, .03), new(3, "c", 30, .04)];
        table.SetBinding(ItemsControl.ItemsSourceProperty, new Binding { Source = rows, NotifyOnTargetUpdated = true });
        try
        {
            window.Show(); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            sort.Sort(table.Columns[0], false); sort.Sort(table.Columns[1], true); sort.Sort(table.Columns[1], true);
            Assert.Equal([2, 3, 1], table.Items.Cast<CommonModalParameter>().Select(r => r.Number));
            table.Columns[0].DisplayIndex = 1;
            table.SetBinding(ItemsControl.ItemsSourceProperty, new Binding { Source = rows.Reverse().ToArray(), NotifyOnTargetUpdated = true });
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Assert.Equal([2, 3, 1], table.Items.Cast<CommonModalParameter>().Select(r => r.Number));
            Assert.Equal(ListSortDirection.Ascending, table.Columns[0].SortDirection);
            Assert.Equal(ListSortDirection.Descending, table.Columns[1].SortDirection);
            sort.Sort(table.Columns[1], false);
            Assert.Equal([1, 2, 3], table.Items.Cast<CommonModalParameter>().Select(r => r.Number));
            Assert.Null(table.Columns[0].SortDirection); Assert.Single(table.Items.SortDescriptions);
        }
        finally { window.Close(); }
    });

    [Theory][InlineData(0, 0)][InlineData(0, 1)][InlineData(0, 2)]
    [InlineData(1, 0)][InlineData(1, 1)][InlineData(2, 0)][InlineData(2, 2)]
    public Task ModalParameterSortingSurvivesDisplayAndResultChanges(int path, int kind) => OnDispatcher(async () =>
    {
        using var files = new Files(); var hardware = new NoHardware(); var vm = new MainWindowViewModel(hardware);
        var view = path == 0 ? (FrameworkElement)new ModalAnalysisView() : new CommonCurrentPanel();
        var window = new Window { DataContext = vm, Content = view, Width = 960, Height = 700,
            Left = -10000, Top = -10000, WindowStyle = WindowStyle.None, ShowInTaskbar = false, ShowActivated = false };
        try
        {
            await new ProjectStore().SaveFileAsync(files.Path("input.mtproj"), ModalPlotFixture.Create(path));
            Assert.True(await vm.OpenProjectAsync(files.Path("input.mtproj")), vm.ErrorMessage);
            if (path == 0 && kind == 1) await vm.RefineSingleAsync(SharedRefinementWeighting.EqualChannel);
            else if (path == 0 && kind == 2) await vm.FitRealModalAsync();
            else if (path == 1 && kind == 1) await vm.RefineSharedAsync(SharedRefinementWeighting.EqualChannel);
            else if (path == 2 && kind == 2) await vm.FitMatrixDynamicsAsync();
            Assert.False(vm.HasError, vm.ErrorMessage);
            window.Show(); await Idle();
            var table = (DataGrid)view.FindName(path == 0 ? "CurrentParametersTable" : "Parameters");
            table.BringIntoView(); await Idle();
            Assert.True(path == 0 ? vm.PrepareCurrentDynamicsExport() : vm.PrepareCommonExport());
            Assert.True(await vm.SaveProjectAsync(files.Path("saved.mtproj")), vm.ErrorMessage);
            Assert.True(await vm.ExportResultsAsync(files.Path("before.csv")), vm.ErrorMessage);
            var result = path == 0 ? (object?)vm.AdvancedModal : vm.CommonCurrent;
            using ModalComparisonModel viewer = path == 0 ? new SingleComparisonModel(vm) : new CommonComparisonModel(vm);
            viewer.SelectedMode = viewer.Modes.Last(); await Idle();
            var key = viewer.SelectedModeKey;
            var column = table.Columns[1];
            var header = SortChildren(table).OfType<DataGridColumnHeader>().Single(h => h.Column == column);
            Assert.True(column.CanUserSort && table.CanUserSortColumns);
            table.SelectedCells.Add(new(table.Items[0], table.Columns[0]));
            table.SelectedCells.Add(new(table.Items[1], column));
            var selectedBeforeSort = table.SelectedCells.Select(c => (c.Item, c.Column)).ToArray();
            var click = typeof(DataGridColumnHeader).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic)!;
            click.Invoke(header, null); await Idle(); click.Invoke(header, null); await Idle();
            Check("sorted");
            Assert.Equal(selectedBeforeSort.Length, table.SelectedCells.Count);
            Assert.All(selectedBeforeSort, cell => Assert.Contains(table.SelectedCells,
                c => ReferenceEquals(c.Item, cell.Item) && ReferenceEquals(c.Column, cell.Column)));
            Assert.False(vm.IsDirty);
            if (path == 0) vm.AnalysisCurve = vm.Curves.Single(c => c.Kind == CurveKind.Phase);
            else vm.CommonCurve = "相位";
            await Idle(); Check("curve changed");
            Assert.Same(result, path == 0 ? (object?)vm.AdvancedModal : vm.CommonCurrent);
            Assert.Equal(key, viewer.SelectedModeKey);
            Assert.Equal(2, Number(table.CurrentCell.Item));
            CheckCopy();
            Assert.True(await vm.ExportResultsAsync(files.Path("after.csv")), vm.ErrorMessage);
            Assert.Equal(await File.ReadAllTextAsync(files.Path("before.csv")), await File.ReadAllTextAsync(files.Path("after.csv")));
            if (kind > 0)
            {
                if (path == 0) vm.SelectSingleModalResult(SingleModalResultKind.Original);
                else vm.SelectCommonResult(CommonModalResultKind.Original);
                await Idle(); Check("result changed");
                Assert.Equal(key, viewer.SelectedModeKey); Assert.Equal(2, Number(table.CurrentCell.Item)); CheckCopy();
                if (path == 0) vm.SelectSingleModalResult((SingleModalResultKind)kind);
                else vm.SelectCommonResult((CommonModalResultKind)kind);
                await Idle(); Check("returned to refinement");
            }
            Assert.True(await vm.OpenProjectAsync(files.Path("saved.mtproj")), vm.ErrorMessage);
            await Idle(); Check("reopened"); CheckCopy();
            if (kind > 0)
            {
                if (path != 0) vm.ClearCommonRefinementCommand.Execute(null);
                else if (kind == 1) vm.ClearSingleRefinementCommand.Execute(null);
                else vm.ClearRealModalCommand.Execute(null);
                await Idle(); Check("refinement removed"); CheckCopy();
            }
            window.Content = new TextBlock(); await Idle(); window.Content = view; await Idle(); Check("returned to page");
            vm.NewProject(); await Idle(); Assert.Empty(table.Items); Assert.Null(column.SortDirection);
            Assert.Empty(table.Items.SortDescriptions);
            Assert.Equal(0, hardware.OpenCalls);
            void Check(string stage)
            {
                Assert.True(column.SortDirection == ListSortDirection.Descending, stage + ": sort indicator lost");
                var frequencies = table.Items.Cast<object>().Select(item => item switch { SingleFrfParameter p => p.FrequencyHz, CommonModalParameter p => p.FrequencyHz, _ => double.NaN }).ToArray();
                Assert.True(frequencies.SequenceEqual(frequencies.OrderDescending()), stage + ": rows not descending");
            }
            void CheckCopy()
            {
                table.SelectedCells.Clear();
                foreach (var row in table.Items) { table.SelectedCells.Add(new(row, table.Columns[0])); table.SelectedCells.Add(new(row, column)); }
                var lines = ResultTableCopy.SelectedText(table).Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
                Assert.Equal(table.Items.Count + 1, lines.Length);
                for (var i = 0; i < table.Items.Count; i++)
                {
                    var row = table.Items[i]; var frequency = row is SingleFrfParameter single ? single.FrequencyHz : ((CommonModalParameter)row).FrequencyHz;
                    Assert.Equal($"{Number(row)}\t{frequency.ToString("R", CultureInfo.InvariantCulture)}", lines[i + 1]);
                }
            }
            static int Number(object row) => row is SingleFrfParameter single ? single.Number : ((CommonModalParameter)row).Number;
        }
        finally { window.DataContext = null; window.Close(); vm.DisposeSignals(); }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout(); }
    });

    private static IEnumerable<DependencyObject> SortChildren(DependencyObject parent)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i); yield return child;
            foreach (var nested in SortChildren(child)) yield return nested;
        }
    }
}
