using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using ModalTesting.Desktop;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using OxyPlot;

internal static partial class Program
{
    private static async Task ValidateSignalSpectrumViewport()
    {
        var output = Path.GetFullPath("artifacts/validation/signal-spectrum-viewport/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")); Directory.CreateDirectory(output);
        var errors = new BindingErrors(); var old = PresentationTraceSources.DataBindingSource.Switch.Level;
        PresentationTraceSources.DataBindingSource.Listeners.Add(errors); PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var hardware = new UnifiedNoHardware(); var vm = new MainWindowViewModel(hardware);
        var window = new MainWindow(vm); PrepareOffscreen(window); var images = new List<string>();
        try
        {
            await vm.InitializeSignalWorkspaceAsync(Path.Combine(output, "workspace.json"));
            Require(await vm.OpenSignalAsync(await ManualSignal(Path.Combine(output, "generated.mtsignal"), false)), vm.ErrorMessage);
            await vm.AnalyzeSignalAsync(); Require(!vm.HasError, vm.ErrorMessage); vm.SelectedTab = 10; window.Show(); await Idle();
            var view = Descendants(window).OfType<SignalAnalysisView>().Single();
            ((ComboBox)view.FindName("PlotLayoutSelector")).SelectedIndex = 3; await Idle();
            var selector = Descendants(view).OfType<ComboBox>().Single(c => AutomationProperties.GetName(c) == "信号频谱显示类型");
            var reset = Descendants(view).OfType<Button>().Single(b => b.Command == vm.ResetSignalZoomCommand);
            var result = vm.SignalResult!; var start = vm.SignalStartSeconds; var end = vm.SignalEndSeconds;
            await vm.SaveSignalOutputAsync(Path.Combine(output, "before.csv"), "spectrum");
            vm.PinSignalFrequency(50, 1); vm.PinSignalFrequency(120, 2);
            ((Button)view.FindName("ReadoutsToggle")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            ((ScrollViewer)view.FindName("PlotScroll")).ScrollToBottom(); await Idle();
            vm.SignalSpectrumPlot!.Axes[0].Zoom(35, 145); vm.SignalSpectrumPlot.InvalidatePlot(false);
            await Capture("fft");
            foreach (var kind in new[] { 1, 2, 0 })
            {
                selector.SelectedIndex = kind; await Idle(); CheckRange();
                Require(vm.SignalSpectrumPlot!.Axes[1].Title.Contains(vm.SignalSpectrumUnit), "Spectrum ordinate unit mismatch");
                Require(vm.SignalFrequencyA?.FrequencyHz == 50 && vm.SignalFrequencyB?.FrequencyHz == 120, "Spectrum type selection lost pinned cursors");
                foreach (var reading in new[] { vm.SignalFrequencyA!, vm.SignalFrequencyB! })
                {
                    var point = result.Spectrum[reading.Bin];
                    Require(reading.Value == (kind == 0 ? point.FftPeakAmplitude : kind == 1 ? point.PowerSpectrum : point.PowerDensity), "Cursor retained stale spectrum value");
                }
                Require(((TextBlock)view.FindName("FrequencyCursorReadout")).Text.Contains(vm.SignalSpectrumUnit), "Cursor unit did not update");
                Require(vm.SignalSpectrumPlot.Annotations.OfType<OxyPlot.Annotations.LineAnnotation>().Count() == 2, "Cursor markers missing");
                if (kind != 0) await Capture(kind == 1 ? "power" : "psd");
            }
            Require(ReferenceEquals(result, vm.SignalResult) && vm.SignalStartSeconds == start && vm.SignalEndSeconds == end, "Viewing modified analysis input or results");
            await vm.SaveSignalOutputAsync(Path.Combine(output, "after.csv"), "spectrum");
            Require(await File.ReadAllTextAsync(Path.Combine(output, "before.csv")) == await File.ReadAllTextAsync(Path.Combine(output, "after.csv")), "Viewing modified CSV");
            var project = Path.Combine(output, "saved.mtproj");
            Require(await vm.SaveProjectAsync(project) && await vm.OpenProjectAsync(project), vm.ErrorMessage); await Idle(); CheckRange();
            Require(vm.SignalFrequencyA is null && vm.SignalFrequencyB is null, "Session-only cursor survived project reopen");
            selector.SelectedIndex = 2; await Idle(); CheckRange();
            Require(reset.IsEnabled, "Spectrum reset disabled"); reset.Command.Execute(reset.CommandParameter); await Idle();
            selector.SelectedIndex = 0; await Idle();
            ((IPlotModel)vm.SignalSpectrumPlot!).Update(true);
            Require(vm.SignalSpectrumPlot.Axes[0].ActualMinimum < 35 && vm.SignalSpectrumPlot.Axes[0].ActualMaximum > 145, "Reset retained stale frequency range");
            await Capture("reset");
            vm.SelectedSignalChannel = 1; await Idle();
            Require(((StackPanel)view.FindName("SignalPlotPlaceholder")).IsVisible && ((TextBlock)view.FindName("SignalPlotPlaceholderTitle")).Text == "尚未计算频谱", "Missing guidance after invalidation");
            await Capture("pending");
            vm.NewProject(); vm.SelectedTab = 10; await Idle(); Require(!reset.IsEnabled && vm.SignalSpectrumPlot is null, "Empty result has active spectrum or reset");
            Require(((StackPanel)view.FindName("SignalPlotPlaceholder")).IsVisible && ((TextBlock)view.FindName("SignalPlotPlaceholderTitle")).Text == "先打开信号记录", "Missing empty-record guidance");
            await Capture("empty");
            Require(hardware.Calls == 0, "Hardware used"); Require(errors.Messages.Count == 0, string.Join("\n", errors.Messages));
            await File.WriteAllTextAsync(Path.Combine(output, "report.json"), JsonSerializer.Serialize(new { Status = "passed", HardwareCalls = hardware.Calls,
                BindingErrors = errors.Messages, Screenshots = images, SystemClipboardModified = false, Source = "generated signals only" }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("Signal spectrum viewport UI passed: " + output);
        }
        finally { window.DataContext = null; vm.DisposeSignals(); window.Close(); PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); PresentationTraceSources.DataBindingSource.Switch.Level = old; }
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout(); }
        void CheckRange()
        {
            ((IPlotModel)vm.SignalSpectrumPlot!).Update(true);
            Require(vm.SignalSpectrumPlot.Axes[0].ActualMinimum == 35 && vm.SignalSpectrumPlot.Axes[0].ActualMaximum == 145, "Spectrum type selection lost frequency view");
        }
        async Task Capture(string name)
        {
            foreach (var width in new[] { 1200, 760 })
            { var path = Path.Combine(output, $"{name}-{width}.png"); await RenderVersionWindow(window, path, width, width == 760 ? 600 : 820); images.Add(path); }
        }
    }
}
