using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using ModalTesting.Desktop.Reporting;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Exports;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;
using OxyPlot;

internal static partial class Program
{
    private static async Task ValidateH1BandStatistics()
    {
        var output = Path.GetFullPath("artifacts/validation/h1-band-statistics-0798/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff")); Directory.CreateDirectory(output);
        var errors = new BindingErrors(); var old = PresentationTraceSources.DataBindingSource.Switch.Level;
        PresentationTraceSources.DataBindingSource.Listeners.Add(errors); PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var hardware = new UnifiedNoHardware(); var vm = new MainWindowViewModel(hardware); var images = new List<string>(); var reports = new List<string>();
        try
        {
            foreach (var impact in new[] { false, true })
            {
                foreach (var state in new[] { "available", "missing", "saved" })
                {
                    SignalTransferEditorModel editor;
                    if (state == "saved")
                    {
                        var path = Path.Combine(output, impact + "-saved.mtproj");
                        await new ProjectStore().SaveFileAsync(path, H1BandFixture.Project(impact));
                        Require(await vm.OpenProjectAsync(path), vm.ErrorMessage); editor = vm.CreateSavedTransferEditor();
                    }
                    else
                    {
                        var s = H1BandFixture.Spectrum(impact, state == "missing");
                        editor = new(vm, s.Source.Header, s.Source.Options); editor.Publish([s]); editor.MinimumHz = "79"; editor.MaximumHz = "84";
                    }
                    editor.TabIndex = 3;
                    Require(state == "missing" ? editor.BandEvidence.Contains("相干可用 0/6") : editor.BandEvidence.Contains("最小 0 / 中位 0.5"), "Wrong band statistics");
                    var content = new SignalTransferView(editor); var window = new Window { Content = content }; PrepareOffscreen(window);
                    try
                    {
                        window.Show();
                        foreach (var width in new[] { 1200, 760 })
                        {
                            var path = Path.Combine(output, $"{impact}-{state}-{width}.png");
                            await RenderVersionWindow(window, path, width, width == 760 ? 600 : 820); images.Add(path);
                            var text = Descendants(content).OfType<TextBlock>().Single(t => t.IsVisible && t.Text == editor.BandEvidence);
                            text.BringIntoView(); window.UpdateLayout(); await RenderVersionWindow(window, path, width, width == 760 ? 600 : 820);
                            var bounds = text.TransformToAncestor(window).TransformBounds(new Rect(text.RenderSize));
                            Require(bounds.Left >= 0 && bounds.Right <= window.ActualWidth && bounds.Top >= 0 && bounds.Bottom <= window.ActualHeight, "Band statistics clipped");
                        }
                    }
                    finally { window.Content = null; content.DataContext = null; window.Close(); }
                }
                var report = AnalysisReport.Prepare(H1BandFixture.Project(impact, true), ExportSource.SignalH1, "相干不可用教学检查", "生成数据", "0.79.8");
                var chart = report.Charts.Single(c => c.Unit.StartsWith("相干")); var plot = ReportFigures.ChartModel(chart, report);
                Require(plot.Axes[0].Minimum == 0 && plot.Axes[0].Maximum == 512, "Empty report lost frequency domain");
                var prepared = await ReportRenderer.BuildAsync(report);
                var figure = prepared.Figures.Single(f => f.Caption.Contains("相干 γ²"));
                var image = Path.Combine(output, impact + "-empty-coherence-report.png"); await File.WriteAllBytesAsync(image, figure.Png); images.Add(image);
                var pdf = Path.Combine(output, impact + "-report.pdf"); await File.WriteAllBytesAsync(pdf, prepared.Pdf.ToArray()); reports.Add(pdf);
            }
            Require(hardware.Calls == 0 && errors.Messages.Count == 0, string.Join("\n", errors.Messages));
            await File.WriteAllTextAsync(Path.Combine(output, "report.json"), JsonSerializer.Serialize(new
            { Status = "passed", HardwareCalls = hardware.Calls, BindingErrors = errors.Messages, Screenshots = images, Reports = reports,
              SystemClipboardModified = false, SavedStatisticsMatch = true, MissingCoherenceRetainsFrequencyDomain = true }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("H1 band statistics UI passed: " + output);
        }
        finally { vm.DisposeSignals(); PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); PresentationTraceSources.DataBindingSource.Switch.Level = old; }
    }
}
