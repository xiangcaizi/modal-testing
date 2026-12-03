using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ModalTesting.Desktop;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Exports;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;

internal static partial class Program
{
    private static async Task ValidateLocalSharedPresentation(MainWindowViewModel vm, MainWindow window, string output, List<string> images)
    {
        var input = Path.Combine(output, "local-shared.mtproj"); var items = SharedModalFixture.Create();
        await new ProjectStore().SaveFileAsync(input, new(items, items[0].Definition.Id, sharedModal: SharedModalFixture.Exact(items)));
        Require(await vm.OpenProjectAsync(input), vm.ErrorMessage); vm.SelectedTab = 7; vm.CommonMethod = vm.CommonMethods[0]; vm.CommonWorkflowStep = 2;
        await Idle();
        var panel = Descendants(window).OfType<LocalSharedResultPanel>().Single();
        var tabs = (TabControl)panel.FindName("ResultTabs"); var parameters = (DataGrid)panel.FindName("Parameters");
        var shapes = (DataGrid)panel.FindName("Components");
        Require(vm.PrepareSharedExport(), "Local export is unavailable");
        Require(vm.SelectedExportContent.Kind == ExportContent.Parameters, "Local result export must start with parameters");
        var before = Path.Combine(output, "local-before.csv"); Require(await vm.ExportResultsAsync(before), vm.ErrorMessage);
        vm.SelectedTab = 7;
        foreach (var width in new[] { 1200, 760 })
        {
            window.Width = width; window.Height = width == 760 ? 600 : 820;
            tabs.SelectedIndex = 0; await Idle();
            parameters.CurrentCell = new(vm.SharedModes.Last(), parameters.Columns[1]);
            Require(vm.SelectedSharedMode!.Number == 2, "Parameter row did not select the displayed mode");
            parameters.SelectedCells.Clear(); parameters.SelectedCells.Add(new(vm.SelectedSharedMode, parameters.Columns[1]));
            System.Windows.Input.CommandManager.InvalidateRequerySuggested(); await Idle();
            Require(((Button)panel.FindName("CopyParameters")).IsEnabled, "Copy button unavailable");
            Require(ResultTableCopy.SelectedText(parameters).StartsWith("频率 Hz"), "Parameter copy header differs");
            await Shot("parameters");
            tabs.SelectedIndex = 1; await Idle();
            ((ComboBox)panel.FindName("CurveSelector")).SelectedItem = "相位";
            ((ComboBox)panel.FindName("PointSelector")).SelectedItem = vm.SharedPoints.Last();
            Require(vm.SharedLocalCurve == "相位" && vm.SelectedSharedPoint == vm.SharedPoints.Last(), "Curve selection did not reach the model");
            await Shot("phase");
            tabs.SelectedIndex = 2; await Idle();
            Require(Equals(((ComboBox)panel.FindName("ModeSelector")).SelectedItem, vm.SelectedSharedMode), "Shape selector lost current mode");
            Require(shapes.Items.Count == items.Length && vm.SharedShapeRows[3].RelativeComponent < 0, "Shape signs or point identities changed");
            await Shot("shapes");
            Require(shapes.Columns[0].IsFrozen && shapes.Columns[0].ActualWidth >= 140, "Shape identity column is not readable");
        }
        // A real shared viewer exercises selectors, mode marking, export routing and small-window layout.
        var gallery = new ModalComparisonWindow(new LocalSharedComparisonModel(vm)) { Owner = window };
        PrepareOffscreen(gallery); gallery.Show();
        try
        {
            var mode = (ComboBox)gallery.FindName("SelectedMode"); mode.SelectedItem = gallery.Model.Modes.First(); await Idle();
            Require(vm.SelectedSharedMode == vm.SharedModes.First() && Equals(parameters.CurrentCell.Item, vm.SelectedSharedMode), "Viewer/table mode synchronization failed");
            foreach (var width in new[] { 1200, 760 })
            {
                var shot = Path.Combine(output, $"local-viewer-{width}.png");
                await RenderVersionWindow(gallery, shot, width, width == 760 ? 600 : 820); images.Add(shot);
            }
            Require(gallery.Model.PrepareExport() && vm.SelectedExportContent.Kind == ExportContent.Parameters, "Viewer export uses a different source/content");
            var after = Path.Combine(output, "local-after.csv"); Require(await vm.ExportResultsAsync(after), vm.ErrorMessage);
            Require(await File.ReadAllTextAsync(before) == await File.ReadAllTextAsync(after), "Viewing changed the parameter export");
            Require(await vm.SaveProjectAsync(input) && await vm.OpenProjectAsync(input), vm.ErrorMessage); await Idle();
            Require(gallery.Model.Cards.Count == items.Length, "Reopen lost linked curves");
            Require(mode.SelectedIndex >= 0 && Equals(((ComboBox)panel.FindName("ModeSelector")).SelectedItem, vm.SelectedSharedMode), "Reopen lost mode selection");
            vm.ExportSharedShapesCommand.Execute(null); Require(vm.SelectedExportContent.Kind == ExportContent.Shapes, "Shape export did not select shapes");
            Require(await vm.ExportResultsAsync(Path.Combine(output, "local-shapes.csv")), vm.ErrorMessage);
            vm.ClearSharedCommand.Execute(null); await Idle();
            Require(gallery.Model.Cards.Count == 0 && parameters.Items.Count == 0 && shapes.Items.Count == 0 && !tabs.IsEnabled, "Cleared result is still displayed");
        }
        finally { gallery.Close(); }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout(); }
        async Task Shot(string name)
        {
            await Idle(); panel.BringIntoView(new Rect(0, 0, panel.ActualWidth, Math.Min(250, panel.ActualHeight))); await Idle();
            var file = Path.Combine(output, $"local-{name}-{(int)window.Width}.png");
            await RenderVersionWindow(window, file, (int)window.Width, (int)window.Height); images.Add(file);
        }
    }
}
