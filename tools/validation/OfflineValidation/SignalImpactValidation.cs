using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ModalTesting.Core.Acquisition;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Signals;
using ModalTesting.TestSupport;

internal static partial class Program
{
    private static async Task ValidateSignalImpacts()
    {
        var directory = Path.GetFullPath("artifacts/validation/signal-impacts/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")); Directory.CreateDirectory(directory);
        var errors = new BindingErrors(); PresentationTraceSources.DataBindingSource.Listeners.Add(errors); PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var fixture = new SignalImpactFixture.Reader(triggers: [12000, 14000, 16384, 20000], modal: true); fixture.Values[2][20040] = 1;
        var path = Path.Combine(directory, "解析敲击记录.mtsignal");
        await using (var writer = await SignalFileWriter.CreateAsync(path, fixture.Header))
        {
            for (var start = 0; start < fixture.SampleCount; start += 4096)
                await writer.AppendAsync(new RawVoltageBlock(start, 3, Enumerable.Range(start, (int)Math.Min(4096, fixture.SampleCount - start)).SelectMany(i => fixture.Values.Select(c => c[i]))));
            await writer.CompleteAsync(fixture.Footer);
        }
        var originalHash = SHA256.HashData(await File.ReadAllBytesAsync(path));
        var model = new MainWindowViewModel(); SignalTransferView? dialog = null; var screenshots = new List<string>();
        try
        {
            await model.OpenSignalAsync(path); model.SignalStartSeconds = "0"; model.SignalEndSeconds = (fixture.SampleCount / fixture.Header.ActualRateHz).ToString("G17", CultureInfo.InvariantCulture); model.SignalSegmentLength = "1024";
            var editor = model.CreateSignalTransferEditor(); editor.AnalysisMode = 1; editor.ImpactThreshold = "10";
            dialog = new(editor); var tabs = (TabControl)dialog.FindName("TransferTabs"); tabs.SelectedIndex = 1;
            await Draw("parameters-wide", 1040, 760); editor.ImpactThreshold = "-1"; await Draw("invalid-compact", 660, 600);
            Require(!editor.CanDetectImpacts, "Invalid parameters allowed detection."); editor.ImpactThreshold = "10";
            await model.DetectSignalImpactsAsync(editor); Require(editor.ImpactRows.Count == 4, editor.Message);
            Require(!editor.ImpactRows[^1].Candidate.CanAccept, "Double impact was not rejected.");
            ((TabControl)dialog.FindName("ImpactTabs")).SelectedIndex = 1;
            await Draw("review-wide", 1040, 760); await Draw("review-compact", 660, 600);
            editor.ImpactIndex = 1; editor.RejectReason = "复核排除示例"; editor.DecideImpact(false); editor.AcceptCleanImpacts();
            Require(editor.ImpactReview?.AcceptedCount == 2, "Batch acceptance overwrote a manual exclusion.");
            editor.ImpactIndex = 0; await model.PreviewSignalImpactAsync(editor); Require(editor.ImpactPlot is not null, editor.Message);
            ((TabControl)dialog.FindName("ImpactTabs")).SelectedIndex = 2; await Draw("waveform-compact", 660, 600);
            editor.ImpactResponseIndex = 1; await model.PreviewSignalImpactAsync(editor); await Draw("second-response-wide", 1040, 760);
            await model.ComputeSignalTransferAsync(editor); Require(editor.Results.Count == 2, editor.Message);
            tabs.SelectedIndex = 2; await Draw("h1-wide", 1040, 760); ((TabControl)dialog.FindName("ChartTabs")).SelectedIndex = 1; await Draw("coherence-compact", 660, 600);
            editor.MinimumHz = "90"; editor.MaximumHz = "150"; Require(model.AddSignalTransferMeasurements(editor), editor.Message);
            model.AnalysisMinimum = "90"; model.AnalysisMaximum = "150"; await model.RunAnalysisAsync(); Require(model.HasFit, model.ErrorMessage);
            var frequency = model.FitResult!.FrequencyHz; Require(Math.Abs(frequency - 120) < .001, "Impulse modal truth failed.");
            var report = ModalTesting.Storage.Exports.AnalysisReport.Prepare(model.CaptureProject(), ModalTesting.Storage.Exports.ExportSource.ImportedFit, "敲击复核验证", "自动验证", "0.34.0");
            var rendered = await ModalTesting.Desktop.Reporting.ReportRenderer.BuildAsync(report);
            await File.WriteAllBytesAsync(Path.Combine(directory, "敲击报告.pdf"), rendered.Pdf.ToArray());
            for (var page = 0; page < rendered.Pages.Count; page++)
                await File.WriteAllBytesAsync(Path.Combine(directory, $"report-page-{page + 1}.png"), rendered.Pages[page]);
            var project = Path.Combine(directory, "敲击工程.mtproj"); Require(await model.SaveProjectAsync(project), model.ErrorMessage);
            var copy = Path.Combine(directory, "另存工程.mtproj"); Require(await model.SaveProjectAsync(copy), model.ErrorMessage);
            model.NewProject(); Require(await model.OpenProjectAsync(copy), model.ErrorMessage); var saved = model.CreateSavedTransferEditor();
            Require(saved.ImpactReview?.AcceptedCount == 2 && saved.ImpactReview.Candidates[1].Reason == "复核排除示例", "Review provenance lost.");
            dialog.DataContext = null; dialog = new(saved); ((TabControl)dialog.FindName("TransferTabs")).SelectedIndex = 1; await Draw("reopened-review", 1040, 760);
            var finalHash = SHA256.HashData(await File.ReadAllBytesAsync(path));
            Require(originalHash.SequenceEqual(finalHash), "Raw recording changed.");
            // Actual v15 artifact from 0.33, when present, proves old fingerprints remain readable.
            var legacy = Path.GetFullPath("artifacts/validation/signal-transfer/20261109-144145/H1 工程.mtproj");
            var legacyChecked = File.Exists(legacy);
            if (legacyChecked) Require((await new ModalTesting.Storage.Projects.ProjectStore().ReadFileWithVersionAsync(legacy)).Version == 15, "Legacy H1 could not be read.");
            Require(errors.Messages.Count == 0, string.Join(Environment.NewLine, errors.Messages));
            await File.WriteAllTextAsync(Path.Combine(directory, "report.json"), JsonSerializer.Serialize(new { Screenshots = screenshots, BindingErrors = errors.Messages,
                Source = "Actual offscreen WPF with analytical three-channel impacts; no acquisition hardware", Frequency = frequency, Accepted = 2, Candidates = 4,
                SaveAsReopened = true, RawUnchanged = true, LegacyV15Read = legacyChecked, PdfPages = rendered.Pages.Count }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("Impact review WPF validation passed: " + directory);
        }
        finally { if (dialog is not null) dialog.DataContext = null; model.DisposeSignals(); PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); }
        async Task Draw(string name, int width, int height)
        {
            var root = (FrameworkElement)dialog!.Content; root.Measure(new Size(width, height)); root.Arrange(new Rect(0, 0, width, height)); root.UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); root.UpdateLayout();
            var button = (Button)dialog.FindName("AddTransfer"); var point = button.TransformToAncestor(root).Transform(new Point());
            Require(point.X >= 0 && point.Y >= 0 && point.X + button.ActualWidth <= width && point.Y + button.ActualHeight <= height, "Action button clipped: " + name);
            var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32); bitmap.Render(root);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap)); var file = Path.Combine(directory, name + ".png");
            using var output = File.Create(file); encoder.Save(output); screenshots.Add(file);
        }
    }
}
