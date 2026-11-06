using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ModalTesting.Acquisition;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Models;
using ModalTesting.Desktop;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;
using OxyPlot.Wpf;

internal static partial class Program
{
    private static async Task ValidateInstrumentPages()
    {
        var directory = Path.GetFullPath("artifacts/validation/ui-round2");
        Directory.CreateDirectory(directory);
        var bindings = new BindingErrors();
        PresentationTraceSources.DataBindingSource.Listeners.Add(bindings);
        PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var model = new MainWindowViewModel();
        var window = new MainWindow(model);
        var root = (FrameworkElement)window.Content;
        var captures = new List<string>();
        try
        {
            model.SelectedTab = 1;
            await Layout(); Save("acquisition-empty");
            var capture = Descendants(root).OfType<AcquisitionView>().Single();
            var accept = (Button)capture.FindName("AcceptButton");
            Require(!accept.IsEnabled, "An empty capture must not be reviewable.");
            model.SelectedTab = 4;
            await Layout(); Save("spectra-empty");
            var spectraView = Descendants(root).OfType<SpectraView>().Single();
            var compute = (Button)spectraView.FindName("ComputeButton");
            Require(!compute.IsEnabled, "No accepted records must disable computation.");
            model.SelectedTab = 8;
            await Layout(); Save("structure-empty");
            var structureView = Descendants(root).OfType<StructureView>().Single();
            Require(!((Button)structureView.FindName("PlayButton")).IsEnabled, "Empty geometry must not play.");

            for (var i = 0; i < 2; i++)
            {
                await model.CaptureSimulationAsync(false);
                await Layout();
                Require(accept.IsEnabled && accept.Command == model.AcceptImpactCommand, "Review button lost its command.");
                accept.Command.Execute(null);
            }
            var scenarioSelector = (ComboBox)capture.FindName("ScenarioSelector");
            scenarioSelector.SelectedItem = model.Scenarios.Single(s => s.Kind == SimulationScenario.DoubleImpact);
            await model.CaptureSimulationAsync(false);
            ((TextBox)capture.FindName("RejectionInput")).Text = "连击示例：第二次接触造成额外脉冲，拒绝参与平均；保留原始波形供复核。";
            ((Button)capture.FindName("RejectButton")).Command.Execute(null);
            await Layout(); Save("acquisition-rejected");
            var table = (DataGrid)capture.FindName("ImpactTable");
            table.SelectedItem = model.ImpactRows[0];
            scenarioSelector.SelectedItem = model.Scenarios[0];
            await Layout();
            Require(model.SelectedImpact?.Number == 1 && model.ImpactRows.Count == 3, "Record selection is not bound.");
            Require(ReferenceEquals(((PlotView)capture.FindName("ForceView")).Model, model.ForcePlot), "Force plot is stale.");
            Save("acquisition-review");
            await Layout(940, 680); Save("acquisition-compact", 940, 680);
            CheckVisible((FrameworkElement)capture.FindName("AcceptButton"));
            CheckPlot((PlotView)capture.FindName("ForceView"), 300, 100);
            var waveScroll = (ScrollViewer)capture.FindName("WaveScroll");
            Require(waveScroll.ScrollableHeight > 0, "Compact waveforms should keep readable height with scrolling.");
            waveScroll.ScrollToEnd(); await Layout(940, 680); Save("acquisition-compact-response", 940, 680); waveScroll.ScrollToTop();
            var captureTabs = (TabControl)capture.FindName("CaptureTabs");
            captureTabs.SelectedIndex = 1;
            await Layout(940, 680); Save("acquisition-settings", 940, 680);
            var setupScroll = (ScrollViewer)capture.FindName("SetupScroll");
            setupScroll.ScrollToEnd();
            await Layout(940, 680); Save("acquisition-settings-lower", 940, 680);
            captureTabs.SelectedIndex = 0;

            model.SelectedTab = 4; await Layout();
            Require(compute.IsEnabled, "Accepted records did not enable spectrum computation.");
            compute.Command.Execute(null);
            await WaitForOperation(); await Layout();
            Require(model.Spectra?.AverageCount == 2, "Rejected record entered the average.");
            Save("spectra-result"); Save("spectra-144dpi", scale: 1.5);
            await Layout(940, 680); Save("spectra-compact", 940, 680);
            CheckVisible(compute);
            CheckPlot((PlotView)spectraView.FindName("H1View"), 300, 120);
            CheckPlot((PlotView)spectraView.FindName("CoherenceView"), 300, 90);
            var plotsScroll = (ScrollViewer)spectraView.FindName("PlotsScroll");
            Require(plotsScroll.ScrollableHeight > 0, "Compact spectra should keep readable height with scrolling.");
            plotsScroll.ScrollToEnd(); await Layout(940, 680); Save("spectra-compact-coherence", 940, 680); plotsScroll.ScrollToTop();
            var spectraTabs = (TabControl)spectraView.FindName("SpectralTabs");
            spectraTabs.SelectedIndex = 1;
            await Layout(940, 680); Save("spectra-data", 940, 680);
            Require(((DataGrid)spectraView.FindName("SpectralTable")).Items.Count == model.SpectralRows.Count, "Spectral rows are missing.");
            model.RemovePreTriggerMean = !model.RemovePreTriggerMean;
            await Layout(940, 680);
            Require(!model.HasSpectra && spectraTabs.SelectedIndex == 0, "Invalidation left the user on an unavailable data tab.");
            Require(((PlotView)spectraView.FindName("H1View")).Visibility == Visibility.Collapsed, "Invalid H1 is still displayed.");
            await model.ComputeSpectraAsync(); model.OpenSpectralAnalysisCommand.Execute(null);
            Require(model.SelectedTab == 2, "Continue action did not open modal analysis.");

            var items = SharedModalFixture.Create();
            var geometry = new StructureGeometry(Enumerable.Range(0, 4).Select(i => new StructureEdge(items[i].Definition.Id, items[i + 1].Definition.Id)));
            var path = Path.Combine(directory, "five-point.mtproj");
            await new ProjectStore().SaveFileAsync(path, new(items, items[0].Definition.Id, sharedModal: SharedModalFixture.Exact(items), structure: geometry));
            Require(await model.OpenProjectAsync(path), model.ErrorMessage);
            model.SelectedTab = 8;
            model.SelectedSharedMode = model.SharedModes[1];
            model.StructureView = model.StructureViews.Single(v => v.Kind == StructureProjection.XZ);
            await Layout(); model.SetStructureViewActive(true); await Layout();
            Require(((ComboBox)window.FindName("MeasurementSelector")).SelectedItem is MeasurementChoice choice && choice.Id == items[0].Definition.Id,
                "Opening a project left the current measurement selector blank.");
            var selector = (ComboBox)window.FindName("MeasurementSelector");
            Require(selector.Text == items[0].Definition.Name && Descendants(selector).OfType<TextBlock>().Any(t => t.Text == items[0].Definition.Name),
                "The current measurement exists but its visible label is blank.");
            Save("structure-mode");
            await Layout(940, 680); Save("structure-compact", 940, 680);
            var play = (Button)structureView.FindName("PlayButton");
            CheckVisible(play); CheckPlot((PlotView)structureView.FindName("GeometryPlot"), 300, 200);
            Require(play.IsEnabled, "A valid mode cannot play.");
            play.Command.Execute(null); model.AdvanceStructureAnimation(TimeSpan.FromSeconds(.5));
            Require(model.StructurePlaying && model.StructurePhase > 0, "Animation did not start.");
            ((Slider)structureView.FindName("PhaseSlider")).Value = 180;
            await Layout(940, 680);
            Require(!model.StructurePlaying && model.StructurePhase == 180, "Manual phase did not pause playback.");
            Save("structure-phase", 940, 680);
            model.StructureEditorExpanded = true;
            var settingsScroll = (ScrollViewer)structureView.FindName("SettingsScroll");
            settingsScroll.ScrollToVerticalOffset(330);
            await Layout(940, 680); Save("structure-editor", 940, 680);
            Require(((ComboBox)structureView.FindName("StartPoint")).Text == model.StructureStart!.Name &&
                ((ComboBox)structureView.FindName("EndPoint")).Text == model.StructureEnd!.Name, "Structure endpoint labels are blank after restoring a project.");
            var connections = (ListBox)structureView.FindName("Connections");
            connections.SelectedIndex = 0;
            await Layout(940, 680);
            model.RemoveStructureEdgeCommand.Execute(null);
            Require(model.Structure.Edges.Count == 3, "Connection selection did not reach the delete command.");
            model.StructureStart = model.StructurePoints[0]; model.StructureEnd = model.StructurePoints[1];
            model.AddStructureEdgeCommand.Execute(null);
            Require(model.Structure.Edges.Count == 4, "Connection could not be restored.");
            model.SetStructureViewActive(true); model.PlayStructureCommand.Execute(null);
            model.SelectedTab = 1;
            Require(!model.StructurePlaying, "Leaving the page did not pause the animation.");

            Require(bindings.Messages.Count == 0, string.Join(Environment.NewLine, bindings.Messages));
            await File.WriteAllTextAsync(Path.Combine(directory, "report.json"), JsonSerializer.Serialize(new
            {
                Screenshots = captures, BindingErrors = bindings.Messages,
                ReviewSelectionAndRejection = true, AcceptedAverageCount = 2,
                InvalidationReturnsToChart = true, ContinueToModalAnalysis = true,
                StructurePlaybackAndManualPhase = true, StructureEditAndLeavePause = true,
                Rendering = "Real WPF controls, 940x680 and 1200x820 DIP, additional 144 DPI raster; simulated records and analytic modal fixture, no hardware validation."
            }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine($"Instrument UI checks passed; {captures.Count} WPF screenshots, no binding errors: {directory}");
        }
        finally
        {
            model.PauseStructureAnimation(); window.DataContext = null;
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            model.NewProject(); window.Close();
            PresentationTraceSources.DataBindingSource.Listeners.Remove(bindings);
        }

        async Task Layout(int width = 1200, int height = 820)
        {
            root.Measure(new Size(width, height)); root.Arrange(new Rect(0, 0, width, height)); root.UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); root.UpdateLayout();
        }
        void Save(string name, int width = 1200, int height = 820, double scale = 1)
        {
            var bitmap = new RenderTargetBitmap((int)(width * scale), (int)(height * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            bitmap.Render(root); var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var output = File.Create(Path.Combine(directory, name + ".png")); encoder.Save(output); captures.Add(name);
        }
        async Task WaitForOperation()
        {
            var deadline = DateTime.UtcNow.AddSeconds(30);
            while (model.IsBusy && DateTime.UtcNow < deadline) await Task.Delay(20);
            Require(!model.IsBusy && !model.HasError, model.ErrorMessage + " Operation timed out.");
        }
        void CheckVisible(FrameworkElement element)
        {
            var bounds = element.TransformToAncestor(root).TransformBounds(new Rect(element.RenderSize));
            Require(bounds.Top >= 0 && bounds.Left >= 0 && bounds.Bottom <= root.ActualHeight && bounds.Right <= root.ActualWidth,
                $"Required control is outside the window: {element.Name}");
        }
        static void CheckPlot(PlotView plot, double minWidth, double minHeight)
        {
            Require(plot.ActualWidth >= minWidth && plot.ActualHeight >= minHeight, $"Plot too small: {plot.Name} {plot.ActualWidth}x{plot.ActualHeight}");
        }
    }
}
