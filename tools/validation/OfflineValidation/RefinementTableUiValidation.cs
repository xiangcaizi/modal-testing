using System.Globalization;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using ModalTesting.Core.Models;
using ModalTesting.Desktop;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;

internal static partial class Program
{
    private static async Task ValidateRefinementTables(MainWindowViewModel vm, MainWindow window, bool common, string output, List<string> images)
    {
        var prefix = common ? "shared" : "single";
        var file = Path.Combine(output, prefix + "-refinement-copy.mtproj");
        await new ProjectStore().SaveFileAsync(file, common ? ModalFocusFixture.Common(false) : ModalFocusFixture.Single());
        Require(await vm.OpenProjectAsync(file), vm.ErrorMessage);
        if (common) await vm.RefineSharedAsync(SharedRefinementWeighting.EqualChannel);
        else await vm.RefineSingleAsync(SharedRefinementWeighting.EqualChannel);
        Require(!vm.HasError, vm.ErrorMessage);
        Require(common ? vm.PrepareCommonExport() : vm.PrepareCurrentDynamicsExport(), "Cannot prepare comparison export");
        var before = Path.Combine(output, prefix + "-before-table-copy.csv");
        Require(await vm.ExportResultsAsync(before), vm.ErrorMessage);
        vm.SelectedTab = common ? 7 : 2; vm.CommonWorkflowStep = 2; await Idle();
        FrameworkElement view = common ? Descendants(window).OfType<AdvancedSharedPanel>().Single() : Descendants(window).OfType<ModalAnalysisView>().Single();
        if (common) ((Expander)view.FindName("RefinementPanel")).IsExpanded = true;
        else { ((TabItem)view.FindName("SingleRefinementPanel")).IsSelected = true; ((Expander)view.FindName("ComplexReviewDetails")).IsExpanded = true; }
        await Idle();
        var comparison = (RefinementChangesTable)view.FindName(common ? "SharedRefinementParameters" : "SingleRefinementParameters");
        var table = (DataGrid)comparison.FindName("Table");
        var copy = (Button)comparison.FindName("CopyButton");
        table.SelectedCells.Clear(); await Idle(); CommandManager.InvalidateRequerySuggested(); await Idle();
        Require(!copy.IsEnabled, "Empty comparison selection can copy");
        var row = (SharedRefinementRow)table.Items[0];
        table.SelectedCells.Add(new(row, table.Columns[0])); table.SelectedCells.Add(new(row, table.Columns[1]));
        CommandManager.InvalidateRequerySuggested(); await Idle();
        Require(copy.IsEnabled, "Comparison copy button is unavailable");
        var text = ResultTableCopy.SelectedText(table);
        Require(text.StartsWith("原频率 Hz\t精修频率 Hz") && text.Contains(row.AfterHz.ToString("R", CultureInfo.InvariantCulture)), "Comparison copy lost headers or precision");
        table.BringIntoView(); await Idle();
        var header = Descendants(table).OfType<DataGridColumnHeader>().Single(h => h.Column == table.Columns[1]);
        typeof(DataGridColumnHeader).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(header, null); await Idle();
        typeof(DataGridColumnHeader).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(header, null); await Idle();
        Require(ResultTableCopy.SelectedText(table) == text, "Sorting changed copied cells");
        await File.WriteAllTextAsync(Path.Combine(output, prefix + "-refinement-copy.tsv"), text);
        foreach (var width in new[] { 1200, 760 })
        {
            window.Width = width; window.Height = width == 760 ? 600 : 820; await Idle(); comparison.BringIntoView(); await Idle();
            var shot = Path.Combine(output, prefix + "-refinement-copy-" + width + ".png");
            await RenderVersionWindow(window, shot, width, (int)window.Height); images.Add(shot);
        }
        if (common)
        {
            var errors = (DataGrid)view.FindName("SharedRefinementErrorsTable");
            var error = (SharedRefinementErrorRow)errors.Items[0];
            errors.SelectedCells.Add(new(error, errors.Columns[0])); errors.SelectedCells.Add(new(error, errors.Columns[2]));
            CommandManager.InvalidateRequerySuggested(); await Idle();
            Require(((Button)view.FindName("CopyRefinementErrorsButton")).IsEnabled, "Response-error copy button unavailable");
            Require(ResultTableCopy.SelectedText(errors).Contains(error.AfterPercent.ToString("R", CultureInfo.InvariantCulture)), "Response-error copy lost precision");
            errors.BringIntoView(); await Idle();
            var shot = Path.Combine(output, "shared-refinement-errors-copy.png");
            await RenderVersionWindow(window, shot, 760, 600); images.Add(shot);
        }
        Require(common ? vm.PrepareCommonExport() : vm.PrepareCurrentDynamicsExport(), "Cannot restore export");
        var after = Path.Combine(output, prefix + "-after-table-copy.csv");
        Require(await vm.ExportResultsAsync(after), vm.ErrorMessage);
        Require(await File.ReadAllTextAsync(before) == await File.ReadAllTextAsync(after), "Table interaction changed export");
        Require(await vm.SaveProjectAsync(file) && await vm.OpenProjectAsync(file), vm.ErrorMessage);
        var reopened = common ? vm.SharedRefinementRows : vm.SingleRefinementRows;
        Require(reopened.Any(r => r.Key == row.Key && r.AfterHz == row.AfterHz), "Saved refinement table differs");
        (common ? vm.ClearSharedRefinementCommand : vm.ClearSingleRefinementCommand).Execute(null); await Idle();
        Require(table.Items.Count == 0 && table.SelectedCells.Count == 0, "Removed refinement left stale comparison cells");
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout(); }
    }
}
