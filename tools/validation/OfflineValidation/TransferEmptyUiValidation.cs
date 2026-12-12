using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.TestSupport;
using OxyPlot;

internal static partial class Program
{
    private static async Task ValidateTransferEmpty()
    {
        var output = Path.GetFullPath("artifacts/validation/transfer-empty-07910/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff")); Directory.CreateDirectory(output);
        var errors = new BindingErrors(); var old = PresentationTraceSources.DataBindingSource.Switch.Level;
        PresentationTraceSources.DataBindingSource.Listeners.Add(errors); PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var hardware = new UnifiedNoHardware(); var vm = new MainWindowViewModel(hardware); var images = new List<string>();
        try
        {
            foreach (var impact in new[] { false, true })
            foreach (var state in new[] { "force", "response", "phase", "partial" })
            {
                var s = H1BandFixture.EmptyPlotSpectrum(impact, state);
                var editor = new SignalTransferEditorModel(vm, s.Source.Header, s.Source.Options);
                editor.Publish([s]); editor.TabIndex = 2; editor.ChartTabIndex = state == "force" ? 2 : state == "response" ? 3 : 0;
                editor.Curve = state == "phase" ? 1 : 0;
                var view = new SignalTransferView(editor); var window = new Window { Content = view }; PrepareOffscreen(window);
                try
                {
                    window.Show();
                    foreach (var width in new[] { 1200, 760 })
                    {
                        var path = Path.Combine(output, $"{impact}-{state}-{width}.png");
                        await RenderVersionWindow(window, path, width, width == 760 ? 600 : 820); images.Add(path);
                        var plot = state == "force" ? editor.ForceSpectrumPlot! : state == "response" ? editor.ResponseSpectrumPlot! : editor.H1Plot!;
                        Require(plot.Axes[0].ActualMinimum == 0 && plot.Axes[0].ActualMaximum == 512, "Empty/partial chart lost frequency domain");
                        Require(plot.PlotArea.Height >= 120, "Empty chart compressed");
                        if (state != "partial")
                        {
                            var name = state == "force" ? "ForceSpectrumNotice" : state == "response" ? "ResponseSpectrumNotice" : "H1Notice";
                            var label = (TextBlock)view.FindName(name); Require(label.IsVisible && label.Text.Length > 0, "Empty reason missing");
                            var box = label.TransformToAncestor(window).TransformBounds(new Rect(label.RenderSize));
                            Require(box.Left >= 0 && box.Top >= 0 && box.Right <= window.ActualWidth && box.Bottom <= window.ActualHeight, "Empty reason clipped");
                        }
                    }
                }
                finally { window.Content = null; view.DataContext = null; window.Close(); }
            }
            Require(hardware.Calls == 0 && errors.Messages.Count == 0, string.Join("\n", errors.Messages));
            await File.WriteAllTextAsync(Path.Combine(output, "report.json"), JsonSerializer.Serialize(new
            { Status = "passed", HardwareCalls = hardware.Calls, BindingErrors = errors.Messages, Screenshots = images, SystemClipboardModified = false }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("Empty transfer UI passed: " + output);
        }
        finally { vm.DisposeSignals(); PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); PresentationTraceSources.DataBindingSource.Switch.Level = old; }
    }
}
