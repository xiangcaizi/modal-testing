using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Signals;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Signals;
using ModalTesting.TestSupport;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    private static async Task<string> ImpactRecord(Files files, bool modal = false)
    {
        var input = new SignalImpactFixture.Reader(modal: modal); var path = files.Path("impacts.mtsignal");
        await using var writer = await SignalFileWriter.CreateAsync(path, input.Header);
        for (var start = 0; start < input.SampleCount; start += 4096)
            await writer.AppendAsync(new RawVoltageBlock(start, 3, Enumerable.Range(start, (int)Math.Min(4096, input.SampleCount - start)).SelectMany(i => input.Values.Select(c => c[i]))));
        await writer.CompleteAsync(input.Footer); return path;
    }
    private static SignalTransferEditorModel ImpactEditor(MainWindowViewModel model)
    {
        model.SignalStartSeconds = "0"; model.SignalEndSeconds = (21500d / 1024).ToString("G17", CultureInfo.InvariantCulture); model.SignalSegmentLength = "1024";
        var editor = model.CreateSignalTransferEditor(); editor.AnalysisMode = 1; editor.ImpactThreshold = "10"; return editor;
    }
    [Fact] public Task ImpactReviewToMultiResponseModalSaveAsAndReopenPreservesDecisionsAndRaw() => OnDispatcher(async () =>
    {
        using var files = new Files(); var model = new MainWindowViewModel(new NoHardware()); var reopened = new MainWindowViewModel(new NoHardware());
        try
        {
            var path = await ImpactRecord(files, true); var rawHash = SHA256.HashData(await File.ReadAllBytesAsync(path));
            await model.OpenSignalAsync(path); var editor = ImpactEditor(model); var window = new SignalTransferView(editor);
            Layout((System.Windows.FrameworkElement)window.Content); Assert.False(editor.CanCompute); Assert.True(editor.CanDetectImpacts);
            await model.DetectSignalImpactsAsync(editor); Assert.Equal(3, editor.ImpactRows.Count); Assert.Equal(0, editor.ImpactReview!.AcceptedCount);
            await model.PreviewSignalImpactAsync(editor); Assert.NotNull(editor.ImpactPlot);
            editor.ImpactIndex = 1; editor.RejectReason = "用于复核的排除试次"; editor.DecideImpact(false); editor.AcceptCleanImpacts();
            Assert.Equal(2, editor.ImpactReview!.AcceptedCount); Assert.True(editor.CanCompute);
            await model.ComputeSignalTransferAsync(editor); Assert.True(editor.HasResults, editor.Message);
            editor.MinimumHz = "90"; editor.MaximumHz = "150"; Assert.True(model.AddSignalTransferMeasurements(editor), editor.Message);
            Assert.Equal(2, model.Measurements.Count); Assert.Single(model.ProjectSignalRecords);
            model.AnalysisMinimum = "90"; model.AnalysisMaximum = "150"; await model.RunAnalysisAsync(); Assert.True(model.HasFit, model.ErrorMessage);
            Assert.InRange(model.FitResult!.FrequencyHz, 119.999, 120.001);
            Assert.True(await model.SaveProjectAsync(files.Path("impact.mtproj")), model.ErrorMessage);
            Assert.True(await model.SaveProjectAsync(files.Path("copy.mtproj")), model.ErrorMessage);
            Assert.True(await reopened.OpenProjectAsync(files.Path("copy.mtproj")), reopened.ErrorMessage);
            var saved = reopened.CreateSavedTransferEditor(); Assert.True(saved.IsImpact); Assert.True(saved.HasResults); Assert.False(saved.CanDetectImpacts);
            Assert.Equal(2, saved.ImpactReview!.AcceptedCount); Assert.Equal("用于复核的排除试次", saved.ImpactReview.Candidates[1].Reason);
            Assert.True(reopened.HasFit); Assert.Equal(rawHash, SHA256.HashData(await File.ReadAllBytesAsync(path))); window.DataContext = null;
        }
        finally { model.DisposeSignals(); reopened.DisposeSignals(); }
    });
    [Fact] public Task ChangingDecisionsOrParametersInvalidatesH1AndCancellationAddsNothing() => OnDispatcher(async () =>
    {
        using var files = new Files(); var model = new MainWindowViewModel(new NoHardware());
        try
        {
            await model.OpenSignalAsync(await ImpactRecord(files)); var editor = ImpactEditor(model);
            await model.DetectSignalImpactsAsync(editor); editor.AcceptCleanImpacts(); await model.ComputeSignalTransferAsync(editor);
            Assert.True(editor.HasResults, editor.Message); editor.DecideImpact(false); Assert.False(editor.HasResults); Assert.False(editor.CanAdd);
            editor.ImpactThreshold = "-1"; Assert.Null(editor.ImpactReview); Assert.False(editor.CanDetectImpacts);
            editor.ImpactThreshold = "10"; var detection = model.DetectSignalImpactsAsync(editor); model.StopSignalOperation(); await detection;
            Assert.Null(editor.ImpactReview); Assert.Single(model.Measurements); Assert.False(editor.Busy);
            await model.DetectSignalImpactsAsync(editor); Assert.NotNull(editor.ImpactReview); editor.Responses[1].Included = false;
            Assert.Null(editor.ImpactReview); Assert.False(editor.CanCompute);
        }
        finally { model.DisposeSignals(); }
    });
}
