using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ModalTesting.Core.Models;
using ModalTesting.Desktop;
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
        var hardware = new UnifiedNoHardware(); var vm = new MainWindowViewModel(hardware);
        var window = new MainWindow(vm) { ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -32000, Top = -32000, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize };
        var root = (FrameworkElement)window.Content; var images = new List<string>();
        try
        {
            window.Show(); var m = NoisySharedFixture.Create(.001)[1]; var path = Path.Combine(output, "versions.mtproj");
            await new ProjectStore().SaveFileAsync(path, new([m], m.Definition.Id)); Require(await vm.OpenProjectAsync(path), vm.ErrorMessage);
            vm.AnalysisMethod = vm.AnalysisMethods.Single(m => m.Kind == AnalysisFitKind.Advanced); vm.AdvancedHighOrder = "20"; await vm.RunAnalysisAsync();
            vm.SuggestAdvancedCommand.Execute(null); await vm.ReconstructAdvancedAsync(); vm.AnalysisVersionName = "A · 严格规则与原重构"; Require(vm.SaveSingleAnalysisVersion(), vm.ErrorMessage);
            vm.SingleCandidateNoiseConfirmed = true; await vm.ReviewSingleCandidatesAsync(); vm.SingleNoiseConfirmed = true; await vm.RefineSingleAsync(SharedRefinementWeighting.H1OutputNoise);
            Require(!vm.HasError, vm.ErrorMessage); vm.AnalysisVersionName = "B · 局部噪声规则与精修"; Require(vm.SaveSingleAnalysisVersion(), vm.ErrorMessage);
            vm.VersionA = vm.AnalysisVersions[0]; vm.VersionB = vm.AnalysisVersions[1]; vm.VersionModeA = vm.VersionAModes[0]; vm.VersionModeB = vm.VersionBModes[0];
            await Render("overview", 1200, 820);
            var view = Descendants(root).OfType<ModalAnalysisView>().Single(); var panel = (AnalysisVersionsPanel)view.FindName("SingleVersionsPanel");
            ((Button)view.FindName("SingleVersionsNavigation")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Render("versions-wide", 1200, 820, panel);
            ((Button)view.FindName("ToggleAnalysisSettings")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Render("versions-compact", 900, 680, panel); await Render("versions-small", 760, 600, panel);
            var curves = (Expander)panel.FindName("VersionCurvesSection"); var candidates = (Expander)panel.FindName("VersionCandidatesSection");
            curves.IsExpanded = true; await Render("curves-wide", 1200, 820, curves); await Render("curves-compact", 900, 680, curves); await Render("curves-small", 760, 600, curves);
            vm.VersionPlotKind = "残差幅值"; await Render("residual-small", 760, 600, curves);
            var plot = (FrameworkElement)panel.FindName("VersionPlotView"); await Render("full-residual-small", 760, 600, plot);
            Require(plot.ActualHeight <= ((ScrollViewer)view.FindName("ResultsScroll")).ViewportHeight + 1, "Version plot is taller than its viewport");
            vm.SelectedTab = 7; await Render("shared-page", 1200, 820);
            var sharedPanel = Descendants(root).OfType<AnalysisVersionsPanel>().Single(p => p.IsVisible); sharedPanel.Expand();
            ((Expander)sharedPanel.FindName("VersionCurvesSection")).IsExpanded = true; await Render("shared-history-plot", 1200, 820);
            vm.SelectedTab = 2; await Render("returned-single-plot", 900, 680, plot);
            candidates.IsExpanded = true; await Render("changes-wide", 1200, 820, candidates); await Render("changes-small", 760, 600, candidates);
            await Render("candidate-table-small", 760, 600, (FrameworkElement)panel.FindName("VersionCandidatesGrid"));
            var grid = (DataGrid)panel.FindName("VersionCandidatesGrid"); var scroll = Descendants(grid).OfType<ScrollViewer>().First(); Require(scroll.ScrollableWidth < 1, "Version candidate table needs horizontal scrolling");
            vm.VersionChangesOnly = false; grid.SelectedItem = vm.VersionCandidateRows.Last(); grid.ScrollIntoView(grid.SelectedItem);
            Require(Equals(vm.VersionCandidateSelection, grid.SelectedItem), "Version candidate focus did not update");
            Require(await vm.ExportSingleVersionComparisonAsync(Path.Combine(output, "curves.csv"), false), vm.ErrorMessage);
            Require(await vm.ExportSingleVersionComparisonAsync(Path.Combine(output, "candidates.csv"), true), vm.ErrorMessage);
            Require(await vm.SaveProjectAsync(path), vm.ErrorMessage); Require(await vm.OpenProjectAsync(path), vm.ErrorMessage);
            Require(vm.AnalysisVersions.Count == 2 && vm.HasVersionCurves && vm.CanCompareSingleCandidates, "Historical comparisons did not reopen");
            await Render("reopened", 900, 680, curves);
            Require(vm.LoadAnalysisVersion(), vm.ErrorMessage); Require(vm.SelectedTab == 2 && !vm.SingleScanPending, "Single copy did not restore the applied view");
            Require(hardware.Calls == 0 && errors.Messages.Count == 0, string.Join("\n", errors.Messages));
            await File.WriteAllTextAsync(Path.Combine(output, "report.json"), JsonSerializer.Serialize(new { HardwareCalls = hardware.Calls, BindingErrors = errors.Messages, Versions = vm.AnalysisVersions.Count,
                Reopened = true, CopyLoaded = true, CurvesExported = true, CandidateChangesExported = true, CandidateRows = vm.VersionCandidateRows.Count, NumericColumnsScrollableWidth = scroll.ScrollableWidth, Screenshots = images }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("Single analysis versions UI validation: " + output);
        }
        finally { window.DataContext = null; vm.DisposeSignals(); window.Close(); PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); PresentationTraceSources.DataBindingSource.Switch.Level = oldLevel; }
        async Task Render(string name, int width, int height, FrameworkElement? target = null)
        {
            window.Width = width; window.Height = height; root.Measure(new Size(width, height)); root.Arrange(new Rect(0, 0, width, height)); root.UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); root.UpdateLayout(); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); root.UpdateLayout();
            if (target is not null)
            {
                var view = Descendants(root).OfType<ModalAnalysisView>().Single(); var scroll = (ScrollViewer)view.FindName("ResultsScroll");
                scroll.ScrollToVerticalOffset(scroll.VerticalOffset + target.TransformToAncestor(scroll).Transform(new Point()).Y); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); root.UpdateLayout();
            }
            var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32); bitmap.Render(root); var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
            var imagePath = Path.Combine(output, name + ".png"); using var stream = File.Create(imagePath); encoder.Save(stream); images.Add(imagePath);
        }
    }
}
