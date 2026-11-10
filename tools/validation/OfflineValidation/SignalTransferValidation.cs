using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Signals;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Signals;
using ModalTesting.TestSupport;

internal static partial class Program
{
    private static async Task ValidateSignalTransfer()
    {
        var directory = Path.GetFullPath("artifacts/validation/signal-transfer/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")); Directory.CreateDirectory(directory);
        var errors = new BindingErrors(); PresentationTraceSources.DataBindingSource.Listeners.Add(errors); PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var fixture = new SignalTransferFixture.Reader(dualMode: true); var path = Path.Combine(directory, "多响应解析记录.mtsignal");
        await using (var writer = await SignalFileWriter.CreateAsync(path, fixture.Header))
        { await writer.AppendAsync(new RawVoltageBlock(0, 3, Enumerable.Range(0, (int)fixture.SampleCount).SelectMany(i => fixture.Values.Select(c => c[i])))); await writer.CompleteAsync(fixture.Footer); }
        var model = new MainWindowViewModel(); SignalTransferView? dialog = null; var screenshots = new List<string>();
        try
        {
            await model.OpenSignalAsync(path); model.SignalStartSeconds = "0"; model.SignalEndSeconds = "3"; model.SignalSegmentLength = "1024";
            model.SignalOverlap = 0; model.SignalWindow = model.SignalWindows.Single(w => w.Kind == SignalWindow.Rectangular);
            var editor = model.CreateSignalTransferEditor(); dialog = new(editor); var tabs = (TabControl)dialog.FindName("TransferTabs");
            await Draw("channels-wide", 1040, 760); await Draw("channels-compact", 660, 600);
            Require(editor.ReferenceIndex == 2 && editor.Responses.Count == 2, "Recorded channel roles/calibrations were not restored.");
            await model.ComputeSignalTransferAsync(editor); Require(editor.Results.Count == 2, editor.Message);
            tabs.SelectedIndex = 2; await Draw("h1-wide", 1040, 760); editor.ResultIndex = 1; editor.Curve = 1; await Draw("phase-compact", 660, 600);
            ((TabControl)dialog.FindName("ChartTabs")).SelectedIndex = 1; await Draw("coherence-compact", 660, 600);
            editor.SetBandFromPlot(90,210); editor.FocusBand();
            ((TabControl)dialog.FindName("ChartTabs")).SelectedIndex = 2; await Draw("force-spectrum-compact", 660, 600);
            ((TabControl)dialog.FindName("ChartTabs")).SelectedIndex = 3; await Draw("response-spectrum-compact", 660, 600);
            Require(editor.ResponseSpectrumPlot!.Axes[0].ActualMinimum==editor.H1Plot!.Axes[0].ActualMinimum,"Frequency axes did not link");
            tabs.SelectedIndex = 3; editor.MinimumHz = "20"; editor.MaximumHz = "210"; await Draw("invalid-band", 660, 600);
            Require(!editor.CanAdd, "Missing force spectrum was silently bridged."); editor.MinimumHz = "90"; await Draw("ready-band", 1040, 760);
            Require(model.AddSignalTransferMeasurements(editor), editor.Message);
            foreach (var s in model.SharedSelections) s.IsSelected = s.Name.StartsWith("H1");
            model.SharedMinimum = "90"; model.SharedMaximum = "210"; model.SharedSeeds = "120,175"; model.SharedReferenceConfirmed = true;
            await model.FitSharedAsync(); Require(model.HasSharedModal, model.ErrorMessage);
            var project = Path.Combine(directory, "H1 工程.mtproj"); Require(await model.SaveProjectAsync(project), model.ErrorMessage);
            var copy = Path.Combine(directory, "另存 H1.mtproj"); Require(await model.SaveProjectAsync(copy), model.ErrorMessage);
            model.NewProject(); Require(await model.OpenProjectAsync(copy), model.ErrorMessage); Require(model.HasSharedModal && model.CurrentSignalTransfer is not null, "H1/fit provenance was not restored.");
            dialog.DataContext = null; dialog = new(model.CreateSavedTransferEditor()); await Draw("reopened-source", 1040, 760);
            Require(errors.Messages.Count == 0, string.Join(Environment.NewLine, errors.Messages));
            await File.WriteAllTextAsync(Path.Combine(directory, "report.json"), JsonSerializer.Serialize(new { Screenshots = screenshots, BindingErrors = errors.Messages,
                Source = "Actual offscreen WPF with analytical three-channel recording; no hardware calls", SharedFrequencies = model.SharedModal!.Modes.Select(m => m.FrequencyHz), SaveAsReopened = true }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("Continuous H1 WPF validation passed: " + directory);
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
