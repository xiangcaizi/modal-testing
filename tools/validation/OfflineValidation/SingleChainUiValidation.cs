using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;
using OxyPlot.Series;

internal static partial class Program
{
    private static async Task ValidateSingleChainUi()
    {
        var output = Path.GetFullPath("artifacts/validation/single-chain-ui/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")); Directory.CreateDirectory(output);
        var errors = new BindingErrors(); var old = PresentationTraceSources.DataBindingSource.Switch.Level;
        PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error; PresentationTraceSources.DataBindingSource.Listeners.Add(errors);
        var hardware = new UnifiedNoHardware(); var vm = new MainWindowViewModel(hardware); var images = new List<string>(); SingleCandidateInspectorWindow? window = null;
        try
        {
            var m = NoisySharedFixture.Create(.001, 7)[1]; var path = Path.Combine(output, "inspection.mtproj");
            await new ProjectStore().SaveFileAsync(path, new([m], m.Definition.Id)); Require(await vm.OpenProjectAsync(path), vm.ErrorMessage);
            vm.AnalysisMethod = vm.AnalysisMethods.Single(a => a.Kind == AnalysisFitKind.Advanced); await vm.RunAnalysisAsync(); vm.SuggestAdvancedCommand.Execute(null); await vm.ReconstructAdvancedAsync();
            Require(!vm.HasError, vm.ErrorMessage); var baseline = vm.AdvancedModal; vm.AdvancedCandidate = vm.AdvancedRows.First(r => r.Included);
            window = new(vm); PrepareOffscreen(window); window.Show();
            var grid = (DataGrid)window.FindName("ChainGrid"); var tabs = (TabControl)window.FindName("InspectorTabs");
            foreach (var (width, height, name) in new[] { (1200, 820, "wide"), (900, 680, "compact"), (760, 600, "small") })
            {
                tabs.SelectedIndex = 0; await Render("local-" + name, width, height);
                Require(grid.ActualHeight > 140, "Candidate rows clipped");
                var plot = (FrameworkElement)window.FindName("LocalPlot"); Require(plot.ActualHeight > 200 && plot.ActualWidth > 300, "Local curve not fully usable");
                tabs.SelectedIndex = 1; await Render("trend-" + name, width, height);
            }
            var target = vm.SingleChainRows.First(r => r.Pole.Key != vm.AdvancedCandidate!.Pole.Key); grid.SelectedItem = target;
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); Require(ReferenceEquals(target, vm.AdvancedCandidate), "Row focus not linked");
            Require(vm.SingleChainTrendPlot!.Series.OfType<ScatterSeries>().All(s => s.Points.Single().X == target.Pole.Order), "Trend highlight not linked");
            vm.SelectOnlyCurrentChainPoleCommand.Execute(null); Require(vm.SingleChainRows.Count(r => r.Included) == 1 && target.Included, "Chain choice failed");
            tabs.SelectedIndex = 2; await Render("reasons-small", 760, 600);
            tabs.SelectedIndex = 3; await Render("strategy-small", 760, 600);
            vm.SuggestCentralRepresentativesCommand.Execute(null); Require(ReferenceEquals(baseline, vm.AdvancedModal), "Inspecting replaced committed result");
            window.Close(); window = null; await vm.ReconstructAdvancedAsync(); Require(!vm.HasError, vm.ErrorMessage);
            Require(await vm.SaveProjectAsync(path) && await vm.OpenProjectAsync(path), vm.ErrorMessage);
            Require(hardware.Calls == 0 && errors.Messages.Count == 0, string.Join("\n", errors.Messages));
            await File.WriteAllTextAsync(Path.Combine(output, "report.json"), JsonSerializer.Serialize(new { HardwareCalls = hardware.Calls, BindingErrors = errors.Messages,
                LinkedFocus = true, CommittedResultPreserved = true, SelectionReopened = true, Screenshots = images }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("Single chain UI validation: " + output);
        }
        finally { window?.Close(); vm.DisposeSignals(); PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); PresentationTraceSources.DataBindingSource.Switch.Level = old; }
        async Task Render(string name, int width, int height)
        { var path = Path.Combine(output, name + ".png"); await RenderVersionWindow(window!, path, width, height); images.Add(path); }
    }
}
