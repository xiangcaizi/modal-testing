using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ModalTesting.Desktop;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using OxyPlot.Wpf;

internal static partial class Program
{
    // Exercise real WPF templates and routed navigation without operating the user's windows.
    private static async Task ValidateWorkbench()
    {
        var directory = Path.GetFullPath("artifacts/validation/ui-workbench");
        Directory.CreateDirectory(directory);
        var evidence = new List<object>();
        var bindings = new BindingErrors();
        PresentationTraceSources.DataBindingSource.Listeners.Add(bindings);
        PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        try
        {
            var model = new MainWindowViewModel();
            var window = new MainWindow(model);
            var root = (FrameworkElement)window.Content;
            var navigation = (ListBox)window.FindName("PageNavigation");
            var pages = (TabControl)window.FindName("PageHost");
            await Layout(1200, 820);
            Save("overview", 1200, 820);
            foreach (var item in navigation.Items.Cast<ListBoxItem>())
            {
                navigation.SelectedItem = item;
                await Layout(940, 680);
                Require(model.SelectedTab == (int)item.Tag && pages.SelectedIndex == model.SelectedTab,
                    "Navigation does not activate the matching workspace: " + item.Content);
                Require(pages.SelectedContent is not null, "Selected page is empty.");
                Save("page-" + item.Tag + "-compact", 940, 680);
                evidence.Add(new { Navigation = item.Content, Page = model.SelectedTab, Width = 940, Height = 680 });
            }

            model.SelectedTab = 2;
            await Layout(1200, 820);
            var analysis = Descendants(root).OfType<ModalAnalysisView>().Single();
            var run = (Button)analysis.FindName("RunFitButton");
            var automatic = (Button)analysis.FindName("AutoAnalyzeButton");
            var source = (ComboBox)analysis.FindName("SourceSelector");
            var method = (ComboBox)analysis.FindName("MethodSelector");
            Require(!run.IsEnabled, "Empty analysis allows fitting.");
            Save("analysis-empty", 1200, 820);
            await model.ImportAsync(Path.GetFullPath("data/fixtures/synthetic/isolated-mode-clean.frf"), _ => null);
            await Layout(1200, 820);
            Require(navigation.SelectedValue is 2, "Import does not update the navigation selection.");
            Save("analysis-input", 1200, 820);
            run.Command.Execute(null);
            Require(model.IsBusy && !run.Command.CanExecute(null), "Fitting does not disable repeated execution.");
            await WaitForOperation();
            Require(!model.HasError && model.AnalysisRows.Count == 1, model.ErrorMessage);
            Require(Math.Abs(model.AnalysisRows[0].FrequencyHz - 503.25) < .1, "Unexpected single-mode result.");
            await Layout(1200, 820);
            Save("analysis-single", 1200, 820);
            Save("analysis-single-150pct", 1200, 820, 1.5);
            await Layout(940, 680);
            Save("analysis-single-compact", 940, 680);
            var before = model.AnalysisRows.ToArray();
            model.AnalysisMinimum = "invalid";
            run.Command.Execute(null);
            await Layout(940, 680);
            Require(model.HasError && model.AnalysisRows.SequenceEqual(before), "Invalid band lost a valid result.");
            Save("analysis-validation-error", 940, 680);
            model.AnalysisMinimum = "350";

            await model.ImportAsync(Path.GetFullPath("data/fixtures/synthetic/overlapping-modes.frf"), _ => null);
            await Layout(1200, 820);
            method.SelectedItem = model.AnalysisMethods[1];
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            automatic.Command.Execute(null);
            await WaitForOperation();
            Require(!model.HasError && model.AnalysisRows.Count == 2 && model.AnalysisChecks.Count == 4, model.ErrorMessage);
            await Layout(1200, 820);
            Save("analysis-joint", 1200, 820);
            await Layout(1440, 900);
            Save("analysis-joint-wide", 1440, 900);
            await Layout(940, 680);
            Save("analysis-joint-compact", 940, 680);
            var results = (ScrollViewer)analysis.FindName("ResultsScroll");
            Descendants(results).OfType<Expander>().Single(x => Equals(x.Header, "初值与频段扰动检查")).IsExpanded = true;
            results.ScrollToVerticalOffset(650);
            await Layout(940, 680);
            Save("analysis-checks-compact", 940, 680);
            source.SelectedItem = model.MultiSources[1];
            await Layout(1200, 820);
            Require(results.VerticalOffset < 1, "Source switch did not return to the result summary.");
            Require(!run.IsEnabled && ((PlotView)analysis.FindName("ResultPlot")).Model is null,
                "Switching to empty H1 retained the FRF result.");
            source.SelectedItem = model.MultiSources[0];
            await Layout(1200, 820);
            Require(model.AnalysisRows.Count == 2, "Returning to FRF lost its result.");
            evidence.Add(new { SingleFrequencyHz = before[0].FrequencyHz, JointFrequenciesHz = model.AnalysisRows.Select(r => r.FrequencyHz).ToArray(),
                Checks = model.AnalysisChecks.Count, SourceSwitch = true, InvalidInputPreservesResult = true, BusyDisablesRun = true });
            var saved = Path.Combine(directory, "ui-example.mtproj");
            Require(await model.SaveProjectAsync(saved), model.ErrorMessage);
            var reopened = new MainWindowViewModel();
            Require(await reopened.OpenProjectAsync(saved), reopened.ErrorMessage);
            Require(reopened.AnalysisRows.SequenceEqual(model.AnalysisRows), "Reopening changed the result.");
            var measurement = (ComboBox)window.FindName("MeasurementSelector");
            measurement.SelectedItem = model.Measurements[0];
            await Layout(1200, 820);
            Require(model.AnalysisRows.Count == 1 && Math.Abs(model.AnalysisRows[0].FrequencyHz - 503.25) < .1,
                "Measurement selector did not restore its own result.");
            await model.CaptureSimulationAsync(false); model.AcceptImpactCommand.Execute(null);
            await model.CaptureSimulationAsync(false); model.AcceptImpactCommand.Execute(null);
            await model.ComputeSpectraAsync(); model.OpenSpectralAnalysisCommand.Execute(null);
            method.SelectedItem = model.AnalysisMethods[0];
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            await model.RunAnalysisAsync();
            Require(!model.HasError && model.AnalysisRows.Count == 1, model.ErrorMessage);
            await Layout(1200, 820);
            Save("analysis-h1", 1200, 820);
            evidence.Add(new { MeasurementSwitch = true, H1FrequencyHz = model.AnalysisRows[0].FrequencyHz, H1Quality = model.AnalysisQuality });
            // Release models from controls before a second view could attach the same OxyPlot model.
            window.DataContext = null;
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            model.NewProject(); // The validation owns this unsaved simulated session; no close dialog.
            window.Close();
            Require(bindings.Messages.Count == 0, string.Join(Environment.NewLine, bindings.Messages));
            await File.WriteAllTextAsync(Path.Combine(directory, "report.json"), JsonSerializer.Serialize(new
            {
                Evidence = evidence,
                BindingErrors = bindings.Messages,
                SavedProjectReopened = true,
                Rendering = "Offscreen WPF controls at 940x680, 1200x820, 1440x900 DIP; additional 144-DPI raster. Not a physical multi-monitor DPI test."
            }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("Workbench navigation, fitting, source switching, save/reopen and WPF rendering passed: " + directory);

            async Task Layout(int width, int height)
            {
                root.Measure(new Size(width, height)); root.Arrange(new Rect(0, 0, width, height)); root.UpdateLayout();
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                root.UpdateLayout();
            }
            void Save(string name, int width, int height, double scale = 1)
            {
                var bitmap = new RenderTargetBitmap((int)(width * scale), (int)(height * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
                bitmap.Render(root);
                var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using var output = File.Create(Path.Combine(directory, name + ".png")); encoder.Save(output);
            }
            async Task WaitForOperation()
            {
                var deadline = DateTime.UtcNow.AddSeconds(30);
                while (model.IsBusy && DateTime.UtcNow < deadline) await Task.Delay(20);
                Require(!model.IsBusy, "Fitting timed out.");
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            }
        }
        finally { PresentationTraceSources.DataBindingSource.Listeners.Remove(bindings); }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private sealed class BindingErrors : TraceListener
    {
        public List<string> Messages { get; } = [];
        public override void Write(string? message) { if (!string.IsNullOrWhiteSpace(message)) Messages.Add(message); }
        public override void WriteLine(string? message) => Write(message);
    }
}
