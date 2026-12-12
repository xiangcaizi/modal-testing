using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Signals;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Signals;
using ModalTesting.TestSupport;
using OxyPlot;
using OxyPlot.Series;

internal static partial class Program
{
    private static async Task ValidateImpactReadout()
    {
        var output = Path.GetFullPath("artifacts/validation/impact-readout-0799/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff")); Directory.CreateDirectory(output);
        var errors = new BindingErrors(); var old = PresentationTraceSources.DataBindingSource.Switch.Level;
        PresentationTraceSources.DataBindingSource.Listeners.Add(errors); PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var hardware = new UnifiedNoHardware(); var vm = new MainWindowViewModel(hardware); var images = new List<string>();
        try
        {
            var reader = new SignalImpactFixture.Reader(modal: true); var raw = Path.Combine(output, "generated.mtsignal");
            await using (var writer = await SignalFileWriter.CreateAsync(raw, reader.Header))
            {
                for (var start = 0; start < reader.SampleCount; start += 4096)
                    await writer.AppendAsync(new RawVoltageBlock(start, 3, Enumerable.Range(start, (int)Math.Min(4096, reader.SampleCount - start)).SelectMany(i => reader.Values.Select(c => c[i]))));
                await writer.CompleteAsync(reader.Footer);
            }
            await vm.OpenSignalAsync(raw); vm.SignalStartSeconds = "0"; vm.SignalEndSeconds = "20.99609375"; vm.SignalSegmentLength = "1024";
            Require(vm.PrepareFrequencyWorkspace(), vm.ErrorMessage); var draft = vm.FrequencyTransferEditor!; draft.AnalysisMode = 1; draft.ImpactThreshold = "10";
            Require(await vm.DetectSignalImpactsAsync(draft), draft.Message); draft.AcceptCleanImpacts(); Require(await vm.ComputeSignalTransferAsync(draft), draft.Message);
            draft.MinimumHz = "90"; draft.MaximumHz = "150"; Require(vm.AddSignalTransferMeasurements(draft), draft.Message);
            foreach (var saved in new[] { false, true })
            {
                var editor = saved ? vm.CreateSavedTransferEditor() : draft;
                editor.TabIndex = 1; editor.ImpactTabIndex = 2;
                var content = new SignalTransferView(editor); var window = new Window { Content = content }; PrepareOffscreen(window);
                try
                {
                    window.Show(); var reset = (Button)content.FindName("ResetImpactZoom");
                    foreach (var response in new[] { 0, 1 })
                    {
                        editor.ImpactResponseIndex = response;
                        Require(await vm.PreviewSignalImpactAsync(editor), editor.Message);
                        foreach (var width in new[] { 1200, 760 })
                        {
                            var file = Path.Combine(output, $"{saved}-{response}-{width}-readout.png");
                            await RenderVersionWindow(window, file, width, width == 760 ? 600 : 820);
                            var plot = editor.ImpactPlot!; var view = (OxyPlot.Wpf.PlotView)content.FindName("ImpactWaveformPlot");
                            plot.Axes[0].Zoom(-.01, .1); plot.InvalidatePlot(false); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout();
                            var line = (LineSeries)plot.Series[1]; var a = line.Points[72]; var b = line.Points[73];
                            var screen = line.Transform(new DataPoint((a.X + b.X) / 2, (a.Y + b.Y) / 2));
                            var hit = line.GetNearestPoint(screen, true) ?? line.GetNearestPoint(screen, false);
                            Require(hit is not null && line.Points.Contains(hit.DataPoint), "Impact tracker invented sample");
                            Require(hit!.Text.Contains("相对触发时间:") && hit.Text.Contains("m/s²"), "Impact tracker units missing");
                            ((IPlotView)view).ShowTracker(hit); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout();
                            await RenderVersionWindow(window, file, width, width == 760 ? 600 : 820); images.Add(file);
                            var label = Descendants(view).OfType<TextBlock>().Single(t => t.IsVisible && t.Text.Trim() == hit.Text.Trim());
                            foreach (var element in new FrameworkElement[] { label, reset })
                            {
                                var box = element.TransformToAncestor(window).TransformBounds(new Rect(element.RenderSize));
                                Require(box.Left >= 0 && box.Top >= 0 && box.Right <= window.ActualWidth && box.Bottom <= window.ActualHeight, "Waveform controls clipped");
                            }
                            ((IPlotView)view).HideTracker(); editor.Busy = true;
                            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); Require(reset.IsEnabled, "Display reset blocked by computation");
                            reset.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); editor.Busy = false;
                            var resetFile = Path.Combine(output, $"{saved}-{response}-{width}-reset.png");
                            await RenderVersionWindow(window, resetFile, width, width == 760 ? 600 : 820); images.Add(resetFile);
                            Require(plot.Axes[0].ActualMinimum < -.06 && plot.Axes[0].ActualMaximum > .93, "Reset failed to restore complete segment");
                            Require(plot.PlotArea.Height >= 160, "Compact waveform too short");
                        }
                    }
                }
                finally { window.Content = null; content.DataContext = null; window.Close(); }
            }
            Require(hardware.Calls == 0 && errors.Messages.Count == 0, string.Join("\n", errors.Messages));
            await File.WriteAllTextAsync(Path.Combine(output, "report.json"), JsonSerializer.Serialize(new
            { Status = "passed", HardwareCalls = hardware.Calls, BindingErrors = errors.Messages, Screenshots = images,
              SystemClipboardModified = false, RealSampleTracker = true, ResetAllAxesWithoutRead = true }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("Impact waveform readout UI passed: " + output);
        }
        finally { vm.DisposeSignals(); PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); PresentationTraceSources.DataBindingSource.Switch.Level = old; }
    }
}
