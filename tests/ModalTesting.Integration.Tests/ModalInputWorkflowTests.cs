using System.IO;
using System.Security.Cryptography;
using ModalTesting.Core.Models;
using ModalTesting.Core.Signals;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;

namespace ModalTesting.Integration.Tests;
public sealed partial class SignalWorkflowTests
{
    private static async Task<MainWindowViewModel> InputDiagnosticModel(Files files, bool narrow = false)
    {
        var vm = new MainWindowViewModel(new NoHardware());
        try
        {
        await vm.OpenSignalAsync(await TransferRecord(files)); TransferOptions(vm); vm.SignalSegmentLength = "512";
        var editor = vm.CreateSignalTransferEditor(); editor.Responses[1].Included = false;
        await vm.ComputeSignalTransferAsync(editor); editor.MinimumHz = narrow ? "118" : "90"; editor.MaximumHz = "180";
        Assert.True(vm.AddSignalTransferMeasurements(editor), editor.Message);
        vm.AnalysisMethod = vm.AnalysisMethods.Single(m => m.Kind == AnalysisFitKind.Advanced);
        vm.AnalysisMinimum = "118"; vm.AnalysisMaximum = "180"; vm.AdvancedLowOrder = "2"; vm.AdvancedHighOrder = "6";
        await vm.RunAnalysisAsync(); Assert.False(vm.HasError, vm.ErrorMessage);
        vm.AdvancedCandidate = vm.AdvancedRows.OrderBy(r => Math.Abs(r.Pole.FrequencyHz - 120)).First();
        return vm;
        }
        catch { vm.DisposeSignals(); throw; }
    }
    [Fact] public Task InputBandRepairPreservesBaselineAndPersistsComparison() => OnDispatcher(async () =>
    {
        using var files = new Files(); var vm = await InputDiagnosticModel(files);
        try
        {
            var baseline = vm.AdvancedModal!; var input = vm.Data; Assert.True(vm.CanExpandModalInput);
            Assert.True(vm.ApplyModalInputBand(), vm.ErrorMessage); Assert.Same(input, vm.Data); Assert.Same(baseline, vm.AdvancedModal);
            Assert.Same(baseline, Assert.Single(vm.AnalysisVersions).Single); Assert.True(vm.SingleScanPending);
            Assert.False(vm.ApplyModalInputBand());
            await vm.RunAnalysisAsync(); Assert.False(vm.HasError, vm.ErrorMessage);
            vm.AnalysisVersionName = "修正后"; Assert.True(vm.SaveSingleAnalysisVersion());
            Assert.Contains("最大频点间隔", vm.VersionInputComparison); Assert.Contains("512 点/段", vm.VersionInputComparison);
            var path = files.Path("diagnosis.mtproj"); Assert.True(await vm.SaveProjectAsync(path)); Assert.True(await vm.OpenProjectAsync(path));
            Assert.Equal(2, vm.AnalysisVersions.Count); Assert.Equal(118, vm.AnalysisVersions.Single(v => v.Name.StartsWith("输入修正前")).Single!.Options.MinimumHz);
        }
        finally { vm.DisposeSignals(); }
    });
    [Fact] public Task WiderSavedSpectrumCreatesNewItemWithoutNeedingRawFile() => OnDispatcher(async () =>
    {
        using var files = new Files(); var vm = await InputDiagnosticModel(files, true);
        try
        {
            var oldId = vm.CurrentMeasurement!.Id; var old = vm.CurrentSignalTransfer!;
            vm.DisposeSignals(); File.Move(files.Path("transfer.mtsignal"), files.Path("temporarily-moved.mtsignal"));
            Assert.True(vm.ApplyModalInputBand(), vm.ErrorMessage);
            Assert.Equal(2, vm.Measurements.Count); Assert.NotEqual(oldId, vm.CurrentMeasurement!.Id);
            Assert.Same(old.Spectrum, vm.CurrentSignalTransfer!.Spectrum); Assert.True(vm.CurrentSignalTransfer.MinimumHz < old.MinimumHz);
            Assert.Null(vm.AdvancedModal); Assert.Single(vm.AnalysisVersions);
            Assert.Equal(old.MinimumHz, vm.CaptureProject().Measurements.Single(m => m.Definition.Id == oldId).Data.SignalTransfer!.MinimumHz);
        }
        finally { vm.DisposeSignals(); }
    });
    [Fact] public Task LongerSegmentsRestoreSourceSettingsAndKeepOriginalMeasurement() => OnDispatcher(async () =>
    {
        using var files = new Files(); var vm = await InputDiagnosticModel(files);
        try
        {
            var original = vm.CurrentSignalTransfer!; var originalScan = vm.AdvancedModal!; var hash = SHA256.HashData(await File.ReadAllBytesAsync(files.Path("transfer.mtsignal")));
            Assert.True(vm.CanPrepareFinerH1); var suggested = vm.ModalInput!.SuggestedSegmentLength!.Value;
            Assert.True(await vm.ReturnModalInputSourceAsync(true), vm.ErrorMessage);
            var editor = vm.FrequencyTransferEditor!; Assert.False(editor.HasResults); Assert.Equal(suggested, editor.Options.SegmentLength);
            Assert.Equal(original.Spectrum.Source.Options.Calibrations, editor.Options.Calibrations); Assert.Equal(original.Spectrum.Source.Options.Channel, editor.ReferenceIndex);
            Assert.Equal(original.Spectrum.Source.ResponseChannel, Assert.Single(editor.Responses, r => r.Included).Index);
            Assert.Same(originalScan, vm.AdvancedModal); Assert.Single(vm.AnalysisVersions);
            await vm.ComputeSignalTransferAsync(editor); Assert.True(editor.HasResults, editor.Message);
            Assert.True(editor.SelectedResult!.Source.AverageCount < original.Spectrum.Source.AverageCount);
            editor.MinimumHz = "90"; editor.MaximumHz = "160";
            Assert.True(vm.AddSignalTransferMeasurements(editor), editor.BandError); Assert.Equal(2, vm.Measurements.Count);
            Assert.NotSame(original, vm.CurrentSignalTransfer);
            // The new FRF owns fresh settings; explicitly choose the low orders supported by this narrow fixture.
            Assert.Equal("24", vm.AdvancedHighOrder);
            vm.AdvancedLowOrder = "2"; vm.AdvancedHighOrder = "6";
            vm.AnalysisMethod = vm.AnalysisMethods.Single(m => m.Kind == AnalysisFitKind.Advanced); await vm.RunAnalysisAsync();
            Assert.False(vm.HasError, vm.ErrorMessage); vm.AnalysisVersionName = "分段修正后"; Assert.True(vm.SaveSingleAnalysisVersion());
            Assert.False(new ModalVersionComparison(vm.VersionA!, vm.VersionB!).InputsMatch);
            Assert.Equal(hash, SHA256.HashData(await File.ReadAllBytesAsync(files.Path("transfer.mtsignal"))));
            Assert.True(await vm.SaveProjectAsync(files.Path("prepared.mtproj")), vm.ErrorMessage);
            Assert.True(await vm.OpenProjectAsync(files.Path("prepared.mtproj")), vm.ErrorMessage);
            Assert.Equal(suggested, vm.FrequencyTransferEditor!.Options.SegmentLength); Assert.Equal(2, vm.AnalysisVersions.Count);
        }
        finally { vm.DisposeSignals(); }
    });
    [Fact] public Task MissingRecordAndUnconfirmedDraftReplacementKeepResults() => OnDispatcher(async () =>
    {
        using var files = new Files(); var vm = await InputDiagnosticModel(files);
        try
        {
            var old = vm.AdvancedModal;
            Assert.True(vm.PrepareFrequencyWorkspace()); var draft = vm.FrequencyTransferEditor!;
            Assert.False(await vm.ReturnModalInputSourceAsync(true)); Assert.Same(draft, vm.FrequencyTransferEditor); Assert.Empty(vm.AnalysisVersions);
            vm.DisposeSignals(); File.Move(files.Path("transfer.mtsignal"), files.Path("moved.mtsignal"));
            Assert.False(await vm.ReturnModalInputSourceAsync(true, _ => true)); Assert.Contains("无法返回", vm.ErrorMessage);
            Assert.Same(old, vm.AdvancedModal); Assert.Empty(vm.AnalysisVersions);
        }
        finally { vm.DisposeSignals(); }
    });
    [Fact] public Task LongerImpactSegmentsRequireNewReviewAndCannotCarryAcceptedDecisions() => OnDispatcher(async () =>
    {
        using var files = new Files(); var vm = new MainWindowViewModel(new NoHardware());
        try
        {
            await vm.OpenSignalAsync(await ImpactRecord(files, true)); var editor = ImpactEditor(vm);
            editor.Responses[1].Included = false; await vm.DetectSignalImpactsAsync(editor); editor.AcceptCleanImpacts();
            await vm.ComputeSignalTransferAsync(editor); editor.MinimumHz = "90"; editor.MaximumHz = "160";
            Assert.True(vm.AddSignalTransferMeasurements(editor), editor.Message); var original = vm.CurrentSignalTransfer!;
            vm.AnalysisMethod = vm.AnalysisMethods.Single(m => m.Kind == AnalysisFitKind.Advanced);
            vm.AnalysisMinimum = "119"; vm.AnalysisMaximum = "160"; vm.AdvancedHighOrder = "8";
            await vm.RunAnalysisAsync(); Assert.False(vm.HasError, vm.ErrorMessage);
            vm.AdvancedCandidate = vm.AdvancedRows.OrderBy(r => Math.Abs(r.Pole.FrequencyHz - 120)).First();
            Assert.True(await vm.ReturnModalInputSourceAsync(true), vm.ModalInputResolutionAdvice + vm.ErrorMessage);
            var draft = vm.FrequencyTransferEditor!; Assert.True(draft.IsImpact); Assert.Null(draft.ImpactReview); Assert.False(draft.CanCompute);
            Assert.Equal(editor.ImpactSettings(), draft.ImpactSettings()); Assert.True(draft.Options.SegmentLength > editor.Options.SegmentLength);
            await vm.DetectSignalImpactsAsync(draft); Assert.NotNull(draft.ImpactReview); Assert.Equal(0, draft.ImpactReview.AcceptedCount);
            Assert.Contains(draft.ImpactReview.Candidates, c => c.Flags.HasFlag(SignalImpactFlags.DoubleImpact));
            Assert.Same(original, vm.CurrentSignalTransfer); Assert.True(original.Spectrum.Source.Impacts!.AcceptedCount > 0);
        }
        finally { vm.DisposeSignals(); }
    });
}
