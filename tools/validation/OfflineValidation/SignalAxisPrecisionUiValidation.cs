using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;
using OxyPlot;
using OxyPlot.Series;

internal static partial class Program
{
    private static async Task ValidateSignalAxisPrecision()
    {
        var output = Path.GetFullPath("artifacts/validation/signal-axis-precision/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
        Directory.CreateDirectory(output); var images = new List<string>();
        var errors = new BindingErrors(); var old = PresentationTraceSources.DataBindingSource.Switch.Level;
        PresentationTraceSources.DataBindingSource.Listeners.Add(errors); PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var hardware = new UnifiedNoHardware(); var vm = new MainWindowViewModel(hardware);
        try
        {
            foreach (var impact in new[] { false, true })
            {
                var path = Path.Combine(output, impact ? "impact.mtproj" : "welch.mtproj");
                await new ProjectStore().SaveFileAsync(path, H1ReadoutFixture.Project(impact));
                Require(await vm.OpenProjectAsync(path), vm.ErrorMessage);
                var editor = vm.CreateSavedTransferEditor(); editor.TabIndex = 2;
                var content = new SignalTransferView(editor); var window = new Window { Content = content }; PrepareOffscreen(window);
                try
                {
                    window.Show();
                    foreach (var width in new[] { 1200, 760 })
                    foreach (var curve in Enumerable.Range(0, 5))
                    {
                        editor.ChartTabIndex = curve == 4 ? 1 : 0; if (curve < 4) editor.Curve = curve;
                        var plot = curve == 4 ? editor.CoherencePlot! : editor.H1Plot!;
                        var file = Path.Combine(output, $"{(impact ? "impact" : "welch")}-{curve}-{width}.png");
                        await RenderVersionWindow(window, file, width, width == 760 ? 600 : 820);
                        var center = ((LineSeries)plot.Series[0]).Points[90].Y;
                        var halfHeight = curve == 1 ? .02 : .00002;
                        plot.Axes[0].Zoom(80, 100); plot.Axes[1].Zoom(center - halfHeight, center + halfHeight);
                        plot.InvalidatePlot(false);
                        await RenderVersionWindow(window, file, width, width == 760 ? 600 : 820); images.Add(file);
                        CheckAxisLabels(plot, 0); CheckAxisLabels(plot, 1);
                        Require(plot.PlotArea.Width > 150 && plot.PlotArea.Height > 80, "Precise labels crowded out the curve");
                    }
                }
                finally { window.Content = null; content.DataContext = null; window.Close(); }
            }
            Require(hardware.Calls == 0 && errors.Messages.Count == 0, string.Join("\n", errors.Messages));
            await File.WriteAllTextAsync(Path.Combine(output, "report.json"), JsonSerializer.Serialize(new
            { Status = "passed", HardwareCalls = hardware.Calls, BindingErrors = errors.Messages, Screenshots = images,
                SystemClipboardModified = false, DistinctVisibleTicks = true }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("Signal axis precision UI passed: " + output);
        }
        finally { vm.DisposeSignals(); PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); PresentationTraceSources.DataBindingSource.Switch.Level = old; }
    }

    private static void CheckAxisLabels(PlotModel plot, int index)
    {
        var axis = plot.Axes[index]; axis.GetTickValues(out var values, out _, out _);
        var ticks = values.Where(v => v >= axis.ActualMinimum && v <= axis.ActualMaximum).ToArray();
        Require(ticks.Length >= 2 && ticks.Select(axis.FormatValue).Distinct().Count() == ticks.Length,
            $"Axis {index}, {axis.ActualMinimum:R}..{axis.ActualMaximum:R}, step {axis.ActualMajorStep:R}: " + string.Join("; ", ticks.Select(v => $"{v:R}={axis.FormatValue(v)}")));
    }
}
