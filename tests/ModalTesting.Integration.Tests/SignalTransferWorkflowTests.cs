using System.IO;
using System.Security.Cryptography;
using System.Windows.Controls;
using System.Windows.Threading;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Signals;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Exports;
using ModalTesting.Storage.Signals;
using ModalTesting.TestSupport;
namespace ModalTesting.Integration.Tests;
public sealed partial class SignalWorkflowTests
{
    private static async Task<string> TransferRecord(Files files, bool dual = false)
    {
        var input = new SignalTransferFixture.Reader(dualMode: dual); var path = files.Path("transfer.mtsignal");
        await using var writer = await SignalFileWriter.CreateAsync(path, input.Header);
        await writer.AppendAsync(new RawVoltageBlock(0, 3, Enumerable.Range(0, (int)input.SampleCount).SelectMany(i => input.Values.Select(c => c[i]))));
        await writer.CompleteAsync(input.Footer); return path;
    }
    private static void TransferOptions(MainWindowViewModel model)
    { model.SignalStartSeconds = "0"; model.SignalEndSeconds = "3"; model.SignalSegmentLength = "1024"; model.SignalOverlap = 0; model.SignalWindow = model.SignalWindows.Single(w => w.Kind == SignalWindow.Rectangular); }
    [Fact] public Task SignalTransferCreatesIndependentMeasurementsFitsAndRestoresSourceWithoutChangingRaw() => OnDispatcher(async () =>
    {
        using var files = new Files(); var model = new MainWindowViewModel(new NoHardware()); var reopened = new MainWindowViewModel(new NoHardware());
        try
        {
            var path = await TransferRecord(files); var hash = SHA256.HashData(await File.ReadAllBytesAsync(path));
            await model.OpenSignalAsync(path); TransferOptions(model); var editor = model.CreateSignalTransferEditor();
            Assert.Equal(2, editor.ReferenceIndex); Assert.Equal(2, editor.Responses.Count); Assert.True(editor.CanCompute);
            var window = new SignalTransferView(editor); Layout((System.Windows.FrameworkElement)window.Content); await Dispatcher.Yield(DispatcherPriority.DataBind);
            Assert.Equal(2, ((ComboBox)window.FindName("ReferenceSelector")).SelectedValue);
            await model.ComputeSignalTransferAsync(editor); Assert.True(editor.HasResults, editor.Message);
            editor.MinimumHz = "20"; editor.MaximumHz = "150"; Assert.False(editor.CanAdd);
            editor.MinimumHz = "90"; Assert.True(editor.CanAdd, editor.BandError);
            Assert.True(model.AddSignalTransferMeasurements(editor), editor.Message); Assert.Equal(2, model.Measurements.Count);
            Assert.NotNull(model.CurrentSignalTransfer); Assert.Single(model.ProjectSignalRecords);
            model.AnalysisMinimum = "90"; model.AnalysisMaximum = "150"; await model.RunAnalysisAsync(); Assert.True(model.HasFit, model.ErrorMessage);
            Assert.InRange(model.FitResult!.FrequencyHz, 119.999, 120.001);
            var snapshot = model.CaptureProject(); var report = AnalysisReport.Prepare(snapshot, ExportSource.ImportedFit, "test", "draft", "test");
            Assert.Contains(report.Fields, f => f.Value == "模拟连续记录 H1"); Assert.Contains(report.Charts, c => c.Title.Contains("连续 H1 相干"));
            Assert.True(await model.SaveProjectAsync(files.Path("h1.mtproj")), model.ErrorMessage);
            Assert.True(await reopened.OpenProjectAsync(files.Path("h1.mtproj")), reopened.ErrorMessage);
            Assert.NotNull(reopened.CurrentSignalTransfer); Assert.True(reopened.HasFit); Assert.True(reopened.CanViewSignalTransfer);
            var saved = reopened.CreateSavedTransferEditor(); Assert.True(saved.HasResults); Assert.False(saved.CanCompute); Assert.False(saved.CanAdd);
            Assert.Single(saved.Responses, r => r.Included);
            var twoForces = saved.Options with { Channel = 1, Calibrations = SignalCalibrationSet.From([saved.Options.Calibrations!.ForChannel(0), saved.Options.Calibrations.ForChannel(2), saved.Options.Calibrations.ForChannel(2)]) };
            var explicitReference = new SignalTransferEditorModel(reopened, saved.Header, twoForces, true, 0);
            Assert.Equal(1, explicitReference.ReferenceIndex); // Saved selection overrides the recording's default reference role.
            Assert.Equal(hash, SHA256.HashData(await File.ReadAllBytesAsync(path))); window.DataContext = null;
        }
        finally { model.DisposeSignals(); reopened.DisposeSignals(); }
    });
    [Fact] public Task SignalTransferSupportsSharedTwoModeFitAndPreservesSignedShapes() => OnDispatcher(async () =>
    {
        using var files = new Files(); var model = new MainWindowViewModel(new NoHardware());
        try
        {
            await model.OpenSignalAsync(await TransferRecord(files, true)); TransferOptions(model); var editor = model.CreateSignalTransferEditor();
            await model.ComputeSignalTransferAsync(editor); editor.MinimumHz = "90"; editor.MaximumHz = "210";
            Assert.True(model.AddSignalTransferMeasurements(editor), editor.Message);
            foreach (var item in model.SharedSelections) item.IsSelected = item.Name.StartsWith("H1");
            model.SharedMinimum = "90"; model.SharedMaximum = "210"; model.SharedSeeds = "120,175"; model.SharedReferenceConfirmed = true;
            await model.FitSharedAsync(); Assert.True(model.HasSharedModal, model.ErrorMessage);
            Assert.InRange(model.SharedModal!.Modes[0].FrequencyHz, 119.99, 120.01); Assert.InRange(model.SharedModal.Modes[1].FrequencyHz, 174.99, 175.01);
            Assert.True(await model.SaveProjectAsync(files.Path("shared.mtproj")), model.ErrorMessage);
            Assert.True(await model.OpenProjectAsync(files.Path("shared.mtproj")), model.ErrorMessage); Assert.True(model.HasSharedModal);
            Assert.Equal(2, model.CaptureProject().Measurements.Count(m => m.Data.SignalTransfer is not null));
        }
        finally { model.DisposeSignals(); }
    });
    [Fact] public Task SignalTransferSelectionChangeClearsPreviewAndCancellationAddsNothing() => OnDispatcher(async () =>
    {
        using var files = new Files(); var model = new MainWindowViewModel(new NoHardware());
        try
        {
            await model.OpenSignalAsync(await TransferRecord(files)); TransferOptions(model); var editor = model.CreateSignalTransferEditor();
            await model.ComputeSignalTransferAsync(editor); editor.Responses[1].Included = false;
            Assert.False(editor.HasResults); Assert.False(editor.CanAdd); Assert.Single(model.Measurements);
            var computation = model.ComputeSignalTransferAsync(editor); model.StopSignalOperation(); await computation;
            Assert.False(editor.HasResults); Assert.False(editor.Busy); Assert.Single(model.Measurements);
        }
        finally { model.DisposeSignals(); }
    });
}
