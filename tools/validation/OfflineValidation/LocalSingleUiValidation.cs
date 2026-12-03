using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using ModalTesting.Desktop;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Exports;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;

internal static partial class Program
{
    private static async Task ValidateLocalSinglePresentation(MainWindowViewModel vm, MainWindow window, string output, List<string> images)
    {
        foreach (var joint in new[] { false, true })
        {
            var prefix = joint ? "local-joint" : "local-single"; var input = Path.Combine(output, prefix + ".mtproj");
            var item = SharedModalFixture.Create(modes: joint ? 2 : 1)[2];
            await new ProjectStore().SaveFileAsync(input, new([item], item.Definition.Id));
            Require(await vm.OpenProjectAsync(input), vm.ErrorMessage);
            vm.AnalysisMethod = vm.AnalysisMethods[joint ? 1 : 0]; vm.AnalysisMinimum = "95"; vm.AnalysisMaximum = joint ? "205" : "145"; vm.AnalysisSeeds = "120,175";
            await vm.RunAnalysisAsync(); Require(vm.HasLocalAnalysisResult && !vm.HasError, vm.ErrorMessage); await Idle();
            var panel = Descendants(window).OfType<ModalAnalysisView>().Single();
            var table = (DataGrid)panel.FindName("ModesTable");
            Require(vm.PrepareLocalAnalysisExport() && vm.SelectedExportContent.Kind == ExportContent.Parameters, "Local default export must be parameters");
            var before = Path.Combine(output, prefix + "-before.csv"); Require(await vm.ExportResultsAsync(before), vm.ErrorMessage);
            vm.SelectedTab = 2; await Idle();
            foreach (var width in new[] { 1200, 760 })
            {
                window.Width = width; window.Height = width == 760 ? 600 : 820; await Idle();
                var row = vm.AnalysisRows.Last(); table.CurrentCell = new(row, table.Columns[1]);
                table.SelectedCells.Clear(); table.SelectedCells.Add(new(row, table.Columns[1])); table.SelectedCells.Add(new(row, table.Columns[3]));
                CommandManager.InvalidateRequerySuggested(); await Idle();
                Require(Equals(vm.SelectedLocalAnalysisMode, row), "Local parameter table did not select displayed mode");
                var copied = ResultTableCopy.SelectedText(table);
                Require(copied.Contains(row.StaticCompliance.ToString("R", System.Globalization.CultureInfo.InvariantCulture)) && row.StaticCompliance < 0, "Signed compliance copy changed value");
                Require(((Button)panel.FindName("CopyLocalParameters")).IsEnabled, "Local copy button unavailable");
                await Shot("parameters", table);
                Require(table.Columns[0].IsFrozen && table.Columns[0].ActualWidth >= 52, "Mode identity is clipped in a narrow table");
                vm.AnalysisCurve = vm.Curves.First(c => c.Label == "相位"); await Idle();
                Require(copied == ResultTableCopy.SelectedText(table), "Curve switch changed copy selection");
                Require(((Button)panel.FindName("OpenSingleComparison")).IsVisible, "Local viewer entry is missing");
                await Shot("phase", (FrameworkElement)panel.FindName("ResultPlot"));
            }
            var viewer = new ModalComparisonWindow(new SingleComparisonModel(vm)) { Owner = window }; PrepareOffscreen(viewer); viewer.Show();
            try
            {
                var selector = (ComboBox)viewer.FindName("SelectedMode"); selector.SelectedItem = viewer.Model.Modes.First(); await Idle();
                CommandManager.InvalidateRequerySuggested(); await Idle();
                Require(((Button)viewer.FindName("SaveProject")).IsEnabled && ((Button)viewer.FindName("ExportCurrentResult")).IsEnabled, "Local viewer save/export actions unavailable");
                Require(Equals(vm.SelectedLocalAnalysisMode, table.CurrentCell.Item), "Local viewer and table differ");
                foreach (var width in new[] { 1200, 760 })
                {
                    var shot = Path.Combine(output, $"{prefix}-viewer-{width}.png");
                    await RenderVersionWindow(viewer, shot, width, width == 760 ? 600 : 820); images.Add(shot);
                }
                Require(viewer.Model.PrepareExport(), "Cannot export local result from viewer");
                var after = Path.Combine(output, prefix + "-after.csv"); Require(await vm.ExportResultsAsync(after), vm.ErrorMessage);
                Require(await File.ReadAllTextAsync(before) == await File.ReadAllTextAsync(after), "Local viewer changed parameter export");
                Require(await vm.SaveProjectAsync(input) && await vm.OpenProjectAsync(input), vm.ErrorMessage); await Idle();
                Require(viewer.Model.Cards.Count == 1 && selector.SelectedIndex >= 0, "Reopen lost local viewer selection");
                vm.ClearAnalysisCommand.Execute(null); await Idle();
                Require(viewer.Model.Cards.Count == 0 && table.Items.Count == 0 && table.SelectedCells.Count == 0, "Cleared local result remains visible");
            }
            finally { viewer.Close(); }
            async Task Shot(string name, FrameworkElement target)
            {
                target.BringIntoView(); await Idle();
                var file = Path.Combine(output, $"{prefix}-{name}-{(int)window.Width}.png");
                await RenderVersionWindow(window, file, (int)window.Width, (int)window.Height); images.Add(file);
            }
        }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout(); }
    }
}
