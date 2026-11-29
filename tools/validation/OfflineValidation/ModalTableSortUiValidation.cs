using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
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
        table.BringIntoView(); await Idle();
        table.SelectedCells.Clear();
        table.SelectedCells.Add(new(table.Items[0], table.Columns[0]));
        table.SelectedCells.Add(new(table.Items[0], table.Columns[1]));
        table.SelectedCells.Add(new(table.Items[1], table.Columns[1]));
        var selected = table.SelectedCells.Select(c => (c.Item, c.Column)).ToArray();
        var copyStatus = (TextBlock)panel.FindName(path == 0 ? "ParameterCopyStatus" : "CopyStatus");
        copyStatus.Text = "已复制所选单元格（含表头）。"; // Seed UI state only; never touch the clipboard.
        await ClickHeader(1); CheckSelection(); await ClickHeader(1); CheckSelection();
        Check(); await Render("refined", 960, 700); CheckSelection();
        await Render("selection-compact", 760, 600); CheckSelection();
        await File.WriteAllTextAsync(Path.Combine(output, prefix + "-sort-selected.tsv"), ResultTableCopy.SelectedText(table));
        result.SelectedValue = path == 0 ? (object)SingleModalResultKind.Original : CommonModalResultKind.Original;
        await Idle(); Check(); Require(table.SelectedCells.Count == 0, "Another result inherited the copy selection");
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
        void CheckSelection()
        {
            Require(table.SelectedCells.Count == selected.Length && selected.All(cell => table.SelectedCells.Any(c =>
                ReferenceEquals(c.Item, cell.Item) && ReferenceEquals(c.Column, cell.Column))), "Sorting changed the selected data");
            Require(copyStatus.Text.Length == 0, "A copied message remained after the selection changed");
            Require(ApplicationCommands.Copy.CanExecute(null, table), "Sorting disabled copying");
            var lines = ResultTableCopy.SelectedText(table).Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
            Require(lines.Length == 3, "Sorted copy omitted selected rows");
            for (var i = 0; i < table.Items.Count; i++)
            {
                var item = table.Items[i]; var values = lines[i + 1].Split('\t');
                var frequency = item is SingleFrfParameter single ? single.FrequencyHz : ((CommonModalParameter)item).FrequencyHz;
                var number = item is SingleFrfParameter p ? p.Number : ((CommonModalParameter)item).Number;
                var hasNumber = selected.Any(c => ReferenceEquals(c.Item, item) && c.Column == table.Columns[0]);
                Require(values[0] == (hasNumber ? number.ToString(CultureInfo.InvariantCulture) : "") &&
                    values[1] == frequency.ToString("R", CultureInfo.InvariantCulture), "Copied values do not follow sorted rows at full precision");
            }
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
