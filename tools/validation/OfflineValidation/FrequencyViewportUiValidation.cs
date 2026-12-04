using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using ModalTesting.Core.Models;
using ModalTesting.Core.Signals;
using ModalTesting.Desktop;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;
using OxyPlot;

internal static partial class Program
{
    private static async Task ValidateFrequencyViewport()
    {
        var output = Path.GetFullPath("artifacts/validation/frequency-viewport/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")); Directory.CreateDirectory(output);
        var errors = new BindingErrors(); var oldLevel = PresentationTraceSources.DataBindingSource.Switch.Level;
        PresentationTraceSources.DataBindingSource.Listeners.Add(errors); PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var hardware = new UnifiedNoHardware(); var vm = new MainWindowViewModel(hardware);
        var window = new MainWindow(vm); PrepareOffscreen(window); var images = new List<string>();
        try
        {
            var project = Path.Combine(output, "imported.mtproj");
            await new ProjectStore().SaveFileAsync(project, ModalPlotFixture.Create(0));
            Require(await vm.OpenProjectAsync(project), vm.ErrorMessage); vm.SelectedTab = 4;
            vm.SelectedFrequencySourceKind = FrequencySourceKind.ImportedFrf; window.Show(); await Idle();
            var page = Descendants(window).OfType<FrequencyWorkspaceView>().Single();
            vm.Plot!.Axes[0].Zoom(25, 45);
            ((ComboBox)page.FindName("ImportedCurveSelector")).SelectedItem = vm.Curves[1]; await Idle();
            Check(vm.Plot!, 25, 45); await Capture("imported-phase");
            var reset = (Button)page.FindName("ResetImportedZoom"); Require(reset.IsEnabled, "Imported reset unavailable");
            reset.Command.Execute(null); await Idle(); Require(vm.Plot!.Axes[0].ActualMinimum < 25, "Imported reset failed");

            var spectrum = SignalTransferFixture.Spectrum(); var input = new SignalTransferInput(spectrum, 90, 150);
            var measurement = new Measurement(new(Guid.NewGuid(), "生成 H1", new("P0", MeasurementDirection.PositiveZ), new("F", MeasurementDirection.PositiveZ)),
                new(input.Response, view: new(90, 150, CurveKind.Magnitude), signalTransfer: input));
            var saved = Path.Combine(output, "saved-h1.mtproj");
            await new ProjectStore().SaveFileAsync(saved, new([measurement], measurement.Definition.Id));
            Require(await vm.OpenProjectAsync(saved), vm.ErrorMessage); vm.OpenSavedFrequencyWorkspace(); await Idle();
            var editor = vm.FrequencyTransferEditor!; editor.TabIndex = 2; await Idle();
            var transfer = Descendants(window).OfType<SignalTransferView>().Single(v => v.IsVisible);
            editor.H1Plot!.Axes[0].Zoom(100, 130);
            Descendants(transfer).OfType<ComboBox>().Single(c => AutomationProperties.GetName(c) == "H1 曲线类型").SelectedIndex = 1; await Idle();
            foreach (var plot in new[] { editor.H1Plot, editor.CoherencePlot, editor.ForceSpectrumPlot, editor.ResponseSpectrumPlot }) Check(plot!, 100, 130);
            await Capture("saved-h1-phase");
            editor.ChartTabIndex = 1; await Idle(); await Capture("saved-h1-coherence");
            ((Button)transfer.FindName("ResetTransferZoom")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Idle();
            Require(editor.H1Plot!.Axes[0].ActualMinimum < 100, "H1 reset failed");
            Require(editor.MinimumHz == "90" && editor.MaximumHz == "150", "View operation changed saved analysis band");
            Require(await vm.SaveProjectAsync(saved) && await vm.OpenProjectAsync(saved), vm.ErrorMessage);
            Require(vm.CurrentSignalTransfer!.Spectrum.Fingerprint == spectrum.Fingerprint && !vm.IsDirty, "H1 save/reopen changed data");

            vm.NewProject(); await vm.CaptureFixtureAsync(false); vm.AcceptImpactCommand.Execute(null); await vm.ComputeSpectraAsync();
            vm.SelectedFrequencySourceKind = FrequencySourceKind.LegacyImpacts; vm.SelectedTab = 4; await Idle();
            var legacy = Descendants(window).OfType<SpectraView>().Single(v => v.IsVisible);
            vm.CoherencePlot!.Axes[0].Zoom(100, 140);
            Descendants(legacy).OfType<ComboBox>().Single(c => c.ItemsSource == vm.Curves).SelectedItem = vm.Curves[1]; await Idle();
            Check(vm.H1Plot!, 100, 140); Check(vm.CoherencePlot!, 100, 140); await Capture("legacy-phase");
            vm.ResetSpectralZoomCommand.Execute(null); await Idle();
            Require(vm.H1Plot!.Axes[0].ActualMinimum == 0 && vm.CoherencePlot!.Axes[0].ActualMinimum == 0, "Legacy reset failed");
            vm.NewProject(); vm.SelectedTab = 4; await Idle(); await Capture("empty");
            Require(hardware.Calls == 0 && errors.Messages.Count == 0, string.Join("\n", errors.Messages));
            await File.WriteAllTextAsync(Path.Combine(output, "report.json"), JsonSerializer.Serialize(new { Status = "passed", HardwareCalls = hardware.Calls,
                BindingErrors = errors.Messages, Screenshots = images, Source = "generated data only", SystemClipboardModified = false }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("Frequency viewport UI passed: " + output);
        }
        finally { window.DataContext = null; vm.DisposeSignals(); window.Close(); PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); PresentationTraceSources.DataBindingSource.Switch.Level = oldLevel; }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout(); }
        async Task Capture(string name)
        {
            foreach (var width in new[] { 1200, 760 })
            { var path = Path.Combine(output, $"{name}-{width}.png"); await RenderVersionWindow(window, path, width, width == 760 ? 600 : 820); images.Add(path); }
        }
        static void Check(PlotModel plot, double low, double high)
        { ((IPlotModel)plot).Update(true); Require(plot.Axes[0].ActualMinimum == low && plot.Axes[0].ActualMaximum == high, "Frequency range lost"); }
    }
}
