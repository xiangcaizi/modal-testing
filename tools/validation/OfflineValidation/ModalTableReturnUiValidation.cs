using System.IO;
using System.Windows;
using System.Windows.Controls;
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
            void Check()
            {
                var number = table.CurrentCell.Item switch { SingleFrfParameter p => p.Number, CommonModalParameter p => p.Number, _ => -1 };
                Require(number == 2 && viewer.Model.SelectedMode!.Number == 2, "Returning table retained another mode");
                foreach (var card in viewer.Model.Cards)
                    Require(card.Primary.Annotations.OfType<LineAnnotation>().Single().X == viewer.Model.SelectedMode!.FrequencyHz, "Marker and table focus disagree");
            }
        }
        finally { viewer.Close(); }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); owner.UpdateLayout(); }
    }
}
