using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;

internal static partial class Program
{
    private static async Task ValidateSingleVersionsUi()
    {
        var output = Path.GetFullPath("artifacts/validation/single-versions-ui/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")); Directory.CreateDirectory(output);
        var errors = new BindingErrors(); var oldLevel = PresentationTraceSources.DataBindingSource.Switch.Level;
        PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error; PresentationTraceSources.DataBindingSource.Listeners.Add(errors);
        var hardware = new UnifiedNoHardware(); var vm = new MainWindowViewModel(hardware); AnalysisVersionsWindow? window = null; var images = new List<string>();
        try
        {
            var m = NoisySharedFixture.Create(.001)[1]; var path = Path.Combine(output, "versions.mtproj"); await new ProjectStore().SaveFileAsync(path, new([m], m.Definition.Id));
            Require(await vm.OpenProjectAsync(path), vm.ErrorMessage); vm.AnalysisMethod = vm.AnalysisMethods.Single(m => m.Kind == AnalysisFitKind.Advanced); vm.AdvancedHighOrder = "20";
            await vm.RunAnalysisAsync(); vm.SuggestAdvancedCommand.Execute(null); await vm.ReconstructAdvancedAsync(); vm.AnalysisVersionName = "A · 严格规则与原重构"; Require(vm.SaveSingleAnalysisVersion(), vm.ErrorMessage);
            vm.SingleCandidateNoiseConfirmed = true; await vm.ReviewSingleCandidatesAsync(); vm.SingleNoiseConfirmed = true; await vm.RefineSingleAsync(SharedRefinementWeighting.H1OutputNoise);
            Require(vm.SetSingleRefinementAdoption(true), vm.ErrorMessage);
            Require(!vm.HasError, vm.ErrorMessage); vm.AnalysisVersionName = "B · 局部噪声规则与精修"; Require(vm.SaveSingleAnalysisVersion(), vm.ErrorMessage);
            vm.VersionA = vm.AnalysisVersions[0]; vm.VersionB = vm.AnalysisVersions[1]; vm.VersionModeA = vm.VersionAModes[0]; vm.VersionModeB = vm.VersionBModes[0];
            window = new(vm, true); PrepareOffscreen(window); window.Show();
            await Render("parameters-wide", 1200, 820); await Render("parameters-small", 760, 600);
            var exportKind = (ComboBox)window.FindName("ExportKind");
            Require((exportKind.SelectedItem as ExportContentOption)?.Kind == ModalTesting.Storage.Exports.ExportContent.DynamicsParameters, "Original version default export differs from displayed parameters");
            Require(await vm.ExportAnalysisVersionAsync(Path.Combine(output,"original-parameters.csv"),vm.VersionExportContent),vm.ErrorMessage);
            vm.VersionA = vm.AnalysisVersions[1]; await Render("adopted-parameters-small", 760, 600);
            Require((exportKind.SelectedItem as ExportContentOption)?.Kind == ModalTesting.Storage.Exports.ExportContent.DynamicsParameters, "Adopted version default export differs from displayed parameters");
            Require(await vm.ExportAnalysisVersionAsync(Path.Combine(output,"refined-parameters.csv"),vm.VersionExportContent),vm.ErrorMessage);
            vm.VersionA = vm.AnalysisVersions[0];
            ((Expander)window.FindName("VersionManagement")).IsExpanded = true; vm.AnalysisMethod = vm.AnalysisMethods.First();
            Require(!window.CanSaveWorking, "Hidden advanced result was offered as current result"); await Render("save-target-guard", 900, 680);
            vm.AnalysisMethod = vm.AnalysisMethods.Single(m => m.Kind == AnalysisFitKind.Advanced); ((Expander)window.FindName("VersionManagement")).IsExpanded = false;
            ((TabItem)window.FindName("VersionCurvesTab")).IsSelected = true;
            await Render("curves-wide", 1200, 820); await Render("curves-compact", 900, 680); await Render("curves-small", 760, 600);
            var selector = (FrameworkElement)window.FindName("VersionASelector"); var plot = (FrameworkElement)window.FindName("VersionPlotView");
            Require(selector.IsVisible && plot.ActualHeight > 150 && plot.TransformToAncestor(window).Transform(new Point(0, plot.ActualHeight)).Y < window.ActualHeight, "Pinned selectors or complete chart are not visible");
            vm.VersionPlotKind = "残差幅值"; await Render("residual-small", 760, 600);
            var enlarged = window.CreateEnlargedPlotWindow(); PrepareOffscreen(enlarged); enlarged.Show();
            try { await RenderVersionWindow(enlarged, Path.Combine(output, "enlarged.png"), 1100, 760); images.Add(Path.Combine(output, "enlarged.png")); }
            finally { enlarged.Close(); }
            ((TabItem)window.FindName("VersionCandidatesTab")).IsSelected = true;
            await Render("chains-wide", 1200, 820); await Render("chains-small", 760, 600);
            Require(vm.VersionDisplayRows.Count < vm.VersionCandidateRows.Count, "Chain grouping did not reduce duplicated rows");
            var grid = (DataGrid)window.FindName("VersionCandidatesGrid"); var scroll = Descendants(grid).OfType<ScrollViewer>().First(); Require(scroll.ScrollableWidth < 1, "Version table requires horizontal scrolling");
            vm.VersionDisplayAllOrders = true; vm.VersionChangesOnly = false; grid.SelectedItem = vm.VersionDisplayRows.Last(); grid.ScrollIntoView(grid.SelectedItem);
            Require(Equals(vm.VersionDisplaySelection, grid.SelectedItem), "Candidate detail did not follow selection"); await Render("all-orders-small", 760, 600);
            Require(await vm.ExportSingleVersionComparisonAsync(Path.Combine(output, "curves.csv"), false), vm.ErrorMessage);
            Require(await vm.ExportSingleVersionComparisonAsync(Path.Combine(output, "candidates.csv"), true), vm.ErrorMessage);
            Require(await vm.SaveProjectAsync(path), vm.ErrorMessage); Require(await vm.OpenProjectAsync(path), vm.ErrorMessage); Require(vm.HasVersionCurves && vm.CanCompareSingleCandidates, "Version comparison did not reopen");
            await Render("reopened", 900, 680); window.Close(); window = new(vm, false); PrepareOffscreen(window); window.Show();
            ((TabItem)window.FindName("VersionCurvesTab")).IsSelected = true; await Render("shared-entry-history", 900, 680);
            Require(!window.CanSaveWorking, "Uncomputed shared method can be saved"); window.Close(); window = null;
            vm.VersionA = vm.AnalysisVersions[1]; Require(vm.LoadAnalysisVersion(), vm.ErrorMessage); Require(vm.SelectedTab == 2 && vm.ContinueSingleScanCommand.CanExecute(null), "Single workflow did not restore");
            await vm.ContinueSingleScanAsync(); Require(!vm.HasError && vm.AdvancedModal!.Options.MaximumOrder == 22, vm.ErrorMessage);
            Require(hardware.Calls == 0 && errors.Messages.Count == 0, string.Join("\n", errors.Messages));
            await File.WriteAllTextAsync(Path.Combine(output, "report.json"), JsonSerializer.Serialize(new { HardwareCalls = hardware.Calls, BindingErrors = errors.Messages, Versions = vm.AnalysisVersions.Count,
                Reopened = true, ContinuationCompleted = true, HiddenResultSaveBlocked = true, CurvesExported = true, CandidateChangesExported = true, NumericColumnsScrollableWidth = scroll.ScrollableWidth, Screenshots = images }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("Single analysis versions UI validation: " + output);
        }
        finally { window?.Close(); vm.DisposeSignals(); PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); PresentationTraceSources.DataBindingSource.Switch.Level = oldLevel; }
        async Task Render(string name, int width, int height) { var path = Path.Combine(output, name + ".png"); await RenderVersionWindow(window!, path, width, height); images.Add(path); }
    }
    private static void PrepareOffscreen(Window window)
    { window.ShowActivated = false; window.ShowInTaskbar = false; window.WindowStartupLocation = WindowStartupLocation.Manual; window.Left = -32000; window.Top = -32000; window.WindowStyle = WindowStyle.None; window.ResizeMode = ResizeMode.NoResize; }
    private static async Task RenderVersionWindow(Window window, string path, int width, int height)
    {
        window.Width = width; window.Height = height; await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout(); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout();
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32); bitmap.Render(window); var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(path); encoder.Save(stream);
    }
}
