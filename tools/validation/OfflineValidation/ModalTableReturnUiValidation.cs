using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;
using OxyPlot.Annotations;

internal static partial class Program
{
    private static async Task ValidateModalTableReturn(MainWindowViewModel vm, Window owner, int path, string output, List<string> images)
    {
        var prefix = path == 0 ? "single" : path == 1 ? "shared" : "matrix";
        var file = Path.Combine(output, prefix + "-table-return.mtproj");
        await new ProjectStore().SaveFileAsync(file, ModalPlotFixture.Create(path));
        Require(await vm.OpenProjectAsync(file), vm.ErrorMessage);
        if (path == 0) await vm.FitRealModalAsync();
        else if (path == 1) await vm.RefineSharedAsync(SharedRefinementWeighting.EqualChannel);
        else await vm.FitMatrixDynamicsAsync();
        Require(!vm.HasError, vm.ErrorMessage); vm.SelectedTab = path == 0 ? 2 : 7; vm.CommonWorkflowStep = 2;
        await Idle();
        FrameworkElement panel = path == 0 ? Descendants(owner).OfType<ModalAnalysisView>().Single() : Descendants(owner).OfType<CommonCurrentPanel>().Single();
        if (path != 0) ((TabControl)panel.FindName("ResultTabs")).SelectedIndex = 0;
        var table = (DataGrid)panel.FindName(path == 0 ? "CurrentParametersTable" : "Parameters");
        table.CurrentCell = new(table.Items[0], table.Columns[path == 2 ? 3 : 1]);
        var viewer = new ModalComparisonWindow(path == 0 ? new SingleComparisonModel(vm) : new CommonComparisonModel(vm)) { Owner = owner };
        PrepareOffscreen(viewer); viewer.Show();
        try
        {
            var selector = (ComboBox)viewer.FindName("SelectedMode");
            Require(path == 0 ? vm.PrepareCurrentDynamicsExport() : vm.PrepareCommonExport(), "Cannot navigate to export");
            await Idle(); Require(!panel.IsLoaded, "Modal page was not unloaded");
            selector.SelectedItem = viewer.Model.Modes.Last(); await Idle();
            vm.SelectedTab = path == 0 ? 2 : 7; await Idle();
            Check();
            table.BringIntoView(); await Idle();
            var shot = Path.Combine(output, prefix + "-table-return.png"); await RenderVersionWindow(owner, shot, 960, 700); images.Add(shot);
            vm.SelectedTab = 6; await Idle();
            if (path == 0) vm.ClearRealModalCommand.Execute(null); else vm.ClearCommonRefinementCommand.Execute(null);
            vm.SelectedTab = path == 0 ? 2 : 7; await Idle(); Check();
            Require(table.CurrentCell.Column.Visibility == Visibility.Visible, "Current cell retained a hidden mass column");
            table.BringIntoView(); await Idle();
            shot = Path.Combine(output, prefix + "-table-return-removed.png"); await RenderVersionWindow(owner, shot, 760, 600); images.Add(shot);
            if (path != 2)
            {
                var many = Path.Combine(output, prefix + "-table-many.mtproj");
                await new ProjectStore().SaveFileAsync(many, ModalSelectionFixture.ManyResults(path == 1));
                Require(await vm.OpenProjectAsync(many), vm.ErrorMessage);
                vm.SelectedTab = path == 0 ? 2 : 7; vm.CommonWorkflowStep = 2; await Idle();
                table = (DataGrid)(path == 0 ? (FrameworkElement)Descendants(owner).OfType<ModalAnalysisView>().Single() : Descendants(owner).OfType<CommonCurrentPanel>().Single())
                    .FindName(path == 0 ? "CurrentParametersTable" : "Parameters");
                selector.SelectedItem = viewer.Model.Modes.Last(); await Idle();
                Require(viewer.Model.SelectedMode!.Number == 14, "Many-row fixture did not select the last mode");
                table.BringIntoView(); await Idle(); CheckRow();
                Descendants(table).OfType<ScrollViewer>().First().ScrollToRightEnd(); await Idle(); CheckRow();
                shot = Path.Combine(output, prefix + "-table-last-mode.png"); await RenderVersionWindow(owner, shot, 960, 700); images.Add(shot); CheckRow();
                shot = Path.Combine(output, prefix + "-table-last-mode-compact.png"); await RenderVersionWindow(owner, shot, 760, 600); images.Add(shot); CheckRow();
            }
            void Check()
            {
                var number = table.CurrentCell.Item switch { SingleFrfParameter p => p.Number, CommonModalParameter p => p.Number, _ => -1 };
                Require(number == 2 && viewer.Model.SelectedMode!.Number == 2, "Returning table retained another mode");
                CheckRow();
                foreach (var card in viewer.Model.Cards)
                    Require(card.Primary.Annotations.OfType<LineAnnotation>().Single().X == viewer.Model.SelectedMode!.FrequencyHz, "Marker and table focus disagree");
            }
            void CheckRow()
            {
                var row = table.ItemContainerGenerator.ContainerFromItem(table.CurrentCell.Item) as DataGridRow;
                Require(row is not null, "Viewed mode has no visible row");
                var viewport = Descendants(table).OfType<ScrollContentPresenter>().First();
                var numberCell = Descendants(row!).OfType<DataGridCell>().Single(c => c.Column == table.Columns[0]);
                Require(table.FrozenColumnCount == 1 && table.Columns[0].IsFrozen && table.Columns[0].DisplayIndex == 0,
                    $"Mode column is not frozen: count={table.FrozenColumnCount}, frozen={table.Columns[0].IsFrozen}, index={table.Columns[0].DisplayIndex}");
                var numberText = Descendants(numberCell).OfType<TextBlock>().Single();
                Require(numberText.TranslatePoint(new Point(), numberCell).X + numberText.ActualWidth <= numberCell.ActualWidth + .5,
                    "Mode number is squeezed out of its frozen cell");
                Require(numberCell.TranslatePoint(new Point(), table).X >= table.RowHeaderWidth - .5,
                    "Horizontal scrolling hid the viewed mode number");
                for (var parent = System.Windows.Media.VisualTreeHelper.GetParent(table); parent is not null; parent = System.Windows.Media.VisualTreeHelper.GetParent(parent))
                    if (parent is ScrollViewer outer)
                    {
                        Require(table.ActualHeight <= Math.Max(100, outer.ViewportHeight) + .5, "Parameter table is taller than the containing page viewport");
                        break;
                    }
                var y = row!.TranslatePoint(new Point(), viewport).Y;
                Require(y >= -.5 && y + row.ActualHeight <= viewport.ActualHeight + .5,
                    $"Viewed mode is clipped outside the table: top={y}, row={row.ActualHeight}, viewport={viewport.ActualHeight}");
                var marks = Descendants(table).OfType<System.Windows.Shapes.Path>().Where(p => p.Name == "ViewedModeMark" && p.IsVisible).ToArray();
                Require(marks.Length == 1 && Equals(marks[0].DataContext, table.CurrentCell.Item), "Current-mode marker is missing or attached to another row");
            }
        }
        finally { viewer.Close(); }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); owner.UpdateLayout(); }
    }
}
