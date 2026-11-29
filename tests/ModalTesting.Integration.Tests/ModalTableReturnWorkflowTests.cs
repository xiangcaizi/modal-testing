using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Exports;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Theory][InlineData(0, 0)][InlineData(0, 1)][InlineData(0, 2)]
    [InlineData(1, 0)][InlineData(1, 1)][InlineData(2, 0)][InlineData(2, 2)]
    public Task ReturningToModalTableRestoresTheModeChosenInTheLinkedViewer(int path, int kind) => OnDispatcher(async () =>
    {
        using var files = new Files(); var hardware = new NoHardware(); var vm = new MainWindowViewModel(hardware);
        var view = path == 0 ? (FrameworkElement)new ModalAnalysisView() : new CommonCurrentPanel();
        var pages = new TabControl(); pages.Items.Add(new TabItem { Content = view }); pages.Items.Add(new TabItem { Content = new TextBlock { Text = "其他页面" } });
        var window = new Window { DataContext = vm, Content = pages, Width = 960, Height = 700,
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
            using ModalComparisonModel viewer = path == 0 ? new SingleComparisonModel(vm) : new CommonComparisonModel(vm);
            window.Show(); await Idle();
            var table = (DataGrid)view.FindName(path == 0 ? "CurrentParametersTable" : "Parameters");
            // A small viewport exercises internal scrolling with every result kind, not only current-cell identity.
            table.MaxHeight = 88;
            await Idle();
            Assert.True(table.Items.Count >= 2);
            table.CurrentCell = new(table.Items[0], table.Columns[1]);
            table.SelectedCells.Add(new(table.Items[0], table.Columns[1]));
            if (path == 0) { Assert.True(vm.PrepareCurrentDynamicsExport()); vm.SelectedExportContentKind = ExportContent.DynamicsComparison; }
            else { Assert.True(vm.PrepareCommonExport()); vm.SelectedExportContentKind = ExportContent.CommonCurves; }
            Assert.True(await vm.SaveProjectAsync(files.Path("saved.mtproj")), vm.ErrorMessage);
            Assert.True(await vm.ExportResultsAsync(files.Path("before.csv")), vm.ErrorMessage);
            var result = path == 0 ? (object?)vm.AdvancedModal : vm.CommonCurrent;
            var copied = ResultTableCopy.SelectedText(table);
            pages.SelectedIndex = 1; await Idle(); Assert.False(view.IsLoaded);
            viewer.SelectedMode = viewer.Modes.Last(); var chosen = viewer.SelectedModeKey;
            Assert.Equal(2, viewer.SelectedMode!.Number);
            pages.SelectedIndex = 0; await Idle(); Assert.True(view.IsLoaded);
            Assert.Equal(2, TableNumber()); Assert.Equal(chosen, viewer.SelectedModeKey);
            CheckVisible();
            Assert.Equal(copied, ResultTableCopy.SelectedText(table));
            Assert.Same(result, path == 0 ? (object?)vm.AdvancedModal : vm.CommonCurrent); Assert.False(vm.IsDirty);
            Assert.True(await vm.ExportResultsAsync(files.Path("after.csv")), vm.ErrorMessage);
            Assert.Equal(await File.ReadAllTextAsync(files.Path("before.csv")), await File.ReadAllTextAsync(files.Path("after.csv")));
            // Repeated navigation must not attach duplicate handlers or resurrect the previous focus.
            for (var i = 0; i < 3; i++)
            {
                pages.SelectedIndex = 1; await Idle(); viewer.SelectedMode = viewer.Modes[i % 2];
                pages.SelectedIndex = 0; await Idle(); Assert.Equal(i % 2 + 1, TableNumber());
                CheckVisible();
            }
            if (path != 0)
            {
                var resultTabs = (TabControl)view.FindName("ResultTabs");
                resultTabs.SelectedIndex = 1; await Idle();
                viewer.SelectedMode = viewer.Modes.Last();
                resultTabs.SelectedIndex = 0; await Idle(); CheckVisible();
            }
            Assert.True(await vm.OpenProjectAsync(files.Path("saved.mtproj")), vm.ErrorMessage); await Idle();
            Assert.Equal(viewer.SelectedMode!.Number, TableNumber());
            CheckVisible();
            if (path == 2 && kind == 2) table.CurrentCell = new(table.Items[1], table.Columns[3]);
            pages.SelectedIndex = 1; await Idle(); viewer.SelectedMode = viewer.Modes.Last();
            if (kind > 0)
            {
                if (path != 0) vm.ClearCommonRefinementCommand.Execute(null);
                else if (kind == 1) vm.ClearSingleRefinementCommand.Execute(null);
                else vm.ClearRealModalCommand.Execute(null);
            }
            pages.SelectedIndex = 0; await Idle(); Assert.Equal(2, TableNumber());
            CheckVisible();
            Assert.Equal(Visibility.Visible, table.CurrentCell.Column.Visibility);
            if (path == 2 && kind == 2) Assert.NotEqual(table.Columns[3], table.CurrentCell.Column);
            pages.SelectedIndex = 1; await Idle(); vm.NewProject(); pages.SelectedIndex = 0; await Idle();
            Assert.Empty(table.Items); Assert.False(table.CurrentCell.IsValid); Assert.Empty(viewer.Cards);
            Assert.Equal(0, hardware.OpenCalls);
            int TableNumber() => table.CurrentCell.Item switch { SingleFrfParameter p => p.Number, CommonModalParameter p => p.Number, _ => -1 };
            void CheckVisible()
            {
                Assert.Equal(1, table.FrozenColumnCount); Assert.True(table.Columns[0].IsFrozen);
                var row = Assert.IsType<DataGridRow>(table.ItemContainerGenerator.ContainerFromItem(table.CurrentCell.Item));
                var viewport = ViewerChildren(table).OfType<ScrollContentPresenter>().First();
                var top = row.TranslatePoint(new Point(), viewport).Y;
                Assert.True(top >= -.5 && top + row.ActualHeight <= viewport.ActualHeight + .5,
                    $"Viewed row is clipped: top={top}, height={row.ActualHeight}, viewport={viewport.ActualHeight}");
                var marks = ViewerChildren(table).OfType<System.Windows.Shapes.Path>().Where(p => p.Name == "ViewedModeMark" && p.IsVisible).ToArray();
                Assert.Single(marks); Assert.Same(row.DataContext, marks[0].DataContext);
            }
        }
        finally { window.DataContext = null; window.Close(); vm.DisposeSignals(); }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout(); }
    });
}
