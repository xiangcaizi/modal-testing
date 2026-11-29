using System.ComponentModel;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;

internal static partial class Program
{
    private static async Task ValidateModalTableSort(MainWindowViewModel vm, Window owner, int path, string output, List<string> images)
    {
        var prefix = path == 0 ? "single" : path == 1 ? "shared" : "matrix";
        var file = Path.Combine(output, prefix + "-table-sort.mtproj");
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
        var result = Descendants(panel).OfType<ComboBox>().Single(c => c.GetBindingExpression(ComboBox.SelectedValueProperty)?.ParentBinding.Path.Path == (path == 0 ? "SelectedSingleModalResultKind" : "SelectedCommonResultKind"));
        table.BringIntoView(); await Idle(); await ClickHeader(1); await ClickHeader(1);
        Check(); await Render("refined", 960, 700);
        result.SelectedValue = path == 0 ? (object)SingleModalResultKind.Original : CommonModalResultKind.Original;
        await Idle(); Check();
        if (path == 0)
        {
            var curve = Descendants(panel).OfType<ComboBox>().Single(c => c.GetBindingExpression(ComboBox.SelectedItemProperty)?.ParentBinding.Path.Path == "AnalysisCurve");
            curve.SelectedItem = vm.Curves.Single(c => c.Kind == CurveKind.Phase); await Idle(); Check();
        }
        vm.SelectedTab = 6; await Idle(); vm.SelectedTab = path == 0 ? 2 : 7; await Idle(); Check();
        await Render("original-return", 760, 600);
        if (path == 2)
        {
            result.SelectedValue = CommonModalResultKind.RealModal; await Idle();
            await ClickHeader(3);
            Require(table.Columns[3].SortDirection == ListSortDirection.Ascending, "Mass sort did not start");
            result.SelectedValue = CommonModalResultKind.Original; await Idle();
            Require(table.Columns[3].Visibility == Visibility.Collapsed && table.Columns[3].SortDirection is null && table.Items.SortDescriptions.Count == 0,
                "A hidden mass column still sorts original modes");
            await Render("hidden-mass-cleared", 960, 700);
        }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); owner.UpdateLayout(); }
        async Task ClickHeader(int index)
        {
            table.ScrollIntoView(table.Items[0], table.Columns[index]); await Idle();
            var header = Descendants(table).OfType<DataGridColumnHeader>().Single(h => h.Column == table.Columns[index]);
            typeof(DataGridColumnHeader).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(header, null);
            await Idle();
        }
        void Check()
        {
            Require(table.Columns[1].SortDirection == ListSortDirection.Descending, "Frequency sort arrow lost");
            var header = Descendants(table).OfType<DataGridColumnHeader>().Single(h => h.Column == table.Columns[1]);
            Require(header.SortDirection == ListSortDirection.Descending && Descendants(header).OfType<System.Windows.Shapes.Path>().Single(p => p.Name == "ResultSortArrow").IsVisible,
                "Sort direction is not visibly rendered in the header");
            var values = table.Items.Cast<object>().Select(row => row is SingleFrfParameter single ? single.FrequencyHz : ((CommonModalParameter)row).FrequencyHz).ToArray();
            Require(values.SequenceEqual(values.OrderDescending()), "Parameter rows lost frequency order");
            var key = path == 0 ? vm.SelectedEquivalentParameter!.Number : vm.CommonMode!.Number;
            Require((table.CurrentCell.Item is SingleFrfParameter single ? single.Number : ((CommonModalParameter)table.CurrentCell.Item).Number) == key, "Sorting changed the viewed mode");
        }
        async Task Render(string suffix, int width, int height)
        {
            owner.Width = width; owner.Height = height; await Idle(); table.BringIntoView(); await Idle();
            var shot = Path.Combine(output, prefix + "-table-sort-" + suffix + ".png");
            await RenderVersionWindow(owner, shot, width, height); images.Add(shot);
        }
    }
}
