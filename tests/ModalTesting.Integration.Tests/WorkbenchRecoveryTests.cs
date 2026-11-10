using System.IO;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using ModalTesting.Core.Acquisition;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Projects;
using OxyPlot;
using OxyPlot.Axes;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Fact]
    public Task WelchDraftAndWorkPositionSurviveArchiveSwitchAndReopen() => OnDispatcher(async () =>
    {
        using var files = new Files(); var model = new MainWindowViewModel(new NoHardware()); var reopened = new MainWindowViewModel(new NoHardware());
        try
        {
            var raw = await TransferRecord(files); var hash = SHA256.HashData(await File.ReadAllBytesAsync(raw));
            Assert.True(await model.OpenSignalAsync(raw)); TransferOptions(model); Assert.True(model.OpenFrequencyForCurrentRecord());
            var editor = model.FrequencyTransferEditor!; await model.ComputeSignalTransferAsync(editor); Assert.True(editor.HasResults, editor.Message);
            editor.MinimumHz = "90"; editor.MaximumHz = "150"; editor.TabIndex = 2; editor.ChartTabIndex = 1; editor.Curve = 1;
            editor.H1Plot!.Axes[0].Zoom(90, 160); editor.H1Plot.Axes[1].Zoom(-190, 190);
            var savedView = editor.CaptureDraft(3089).Settings.H1View; Assert.NotNull(savedView);
            var project = files.Path("work.mtproj"); Assert.True(await model.SaveProjectAsync(project), model.ErrorMessage); Assert.False(model.IsDirty);
            Assert.Contains("草稿已随工程保存", editor.PersistenceSummary); Assert.Single(model.Measurements);
            await model.OpenSignalAsync(await files.Record()); Assert.Equal(1, model.FrequencyDraftCount); Assert.False(editor.CanCompute);
            Assert.True(await model.OpenSignalAsync(raw)); Assert.True(model.OpenFrequencyForCurrentRecord()); Assert.Same(editor, model.FrequencyTransferEditor);
            Assert.True(await reopened.OpenProjectAsync(project), reopened.ErrorMessage); Assert.Equal(4, reopened.SelectedTab); Assert.True(reopened.IsModalWorkflow); Assert.False(reopened.IsDirty);
            var restored = reopened.FrequencyTransferEditor!; Assert.False(restored.IsSaved); Assert.True(restored.CanCompute); Assert.True(restored.CanAdd);
            Assert.Equal(editor.Results.Select(r => r.Fingerprint), restored.Results.Select(r => r.Fingerprint)); Assert.Equal(1, restored.ChartTabIndex);
            Assert.Equal(savedView, restored.CaptureDraft(3089).Settings.H1View); Assert.Equal("90", restored.MinimumHz);
            restored.MinimumHz = "91"; Assert.True(reopened.IsDirty); restored.MinimumHz = "90";
            Assert.True(reopened.AddSignalTransferMeasurements(restored, false)); Assert.False(restored.CanAdd); Assert.Contains("未保存", restored.PersistenceSummary);
            Assert.True(await reopened.SaveProjectAsync(files.Path("copy.mtproj")), reopened.ErrorMessage); Assert.Contains("已保存到工程", restored.PersistenceSummary);
            Assert.Equal(hash, SHA256.HashData(await File.ReadAllBytesAsync(raw)));
        }
        finally { model.DisposeSignals(); reopened.DisposeSignals(); }
    });

    [Fact]
    public Task ReopeningRawOverviewRestoresTimeWithoutApplyingEngineeringUnitVerticalScale() => OnDispatcher(async () =>
    {
        using var files = new Files(); var model = new MainWindowViewModel(new NoHardware());
        try
        {
            var raw = await TransferRecord(files); await model.OpenSignalAsync(raw); TransferOptions(model); await model.AnalyzeSignalAsync();
            model.SignalTimePlot!.Axes.Single(a => a.Position == AxisPosition.Bottom).Zoom(.2, .7);
            model.SignalTimePlot.Axes.Single(a => a.Position == AxisPosition.Left).Zoom(-500, 500); model.RememberSignalViewChange();
            Assert.True(await model.OpenSignalAsync(raw), model.ErrorMessage); Assert.Null(model.SignalResult);
            Assert.Equal(.2, model.SignalTimePlot!.Axes.Single(a => a.Position == AxisPosition.Bottom).ActualMinimum);
            Assert.NotEqual(-500, model.SignalTimePlot.Axes.Single(a => a.Position == AxisPosition.Left).ActualMinimum);
        }
        finally { model.DisposeSignals(); }
    });

    [Fact]
    public Task PendingAndRejectedImpactsCanBeSavedBeforeAnyH1Exists() => OnDispatcher(async () =>
    {
        using var files = new Files(); var model = new MainWindowViewModel(new NoHardware());
        try
        {
            await model.OpenSignalAsync(await ImpactRecord(files, true)); _ = ImpactEditor(model); Assert.True(model.PrepareFrequencyWorkspace());
            var editor = model.FrequencyTransferEditor!; editor.AnalysisMode = 1; editor.ImpactThreshold = "10";
            await model.DetectSignalImpactsAsync(editor); Assert.Equal(3, editor.ImpactRows.Count); editor.ImpactIndex = 1; editor.RejectReason = "边界复核"; editor.DecideImpact(false);
            editor.TabIndex = 1; editor.ImpactTabIndex = 1; Assert.False(editor.HasResults);
            var path = files.Path("review.mtproj"); Assert.True(await model.SaveProjectAsync(path), model.ErrorMessage); model.NewProject();
            Assert.True(await model.OpenProjectAsync(path), model.ErrorMessage); editor = model.FrequencyTransferEditor!;
            Assert.Equal(ImpactDecision.Rejected, editor.ImpactReview!.Candidates[1].Decision); Assert.Equal("边界复核", editor.ImpactReview.Candidates[1].Reason);
            Assert.Equal(2, editor.ImpactReview.Candidates.Count(c => c.Decision == ImpactDecision.Pending)); Assert.Equal(1, editor.ImpactIndex);
            editor.AcceptCleanImpacts(); await model.ComputeSignalTransferAsync(editor); Assert.True(editor.HasResults, editor.Message);
            Assert.True(await model.SaveProjectAsync(path), model.ErrorMessage); Assert.True(await model.OpenProjectAsync(path), model.ErrorMessage);
            Assert.Equal(2, model.FrequencyTransferEditor!.ImpactReview!.AcceptedCount); Assert.True(model.FrequencyTransferEditor.HasResults);
        }
        finally { model.DisposeSignals(); }
    });

    [Fact]
    public Task IncompleteEditsSurviveAndRemovingTheirRecordRequiresConfirmation() => OnDispatcher(async () =>
    {
        using var files = new Files(); var model = new MainWindowViewModel(new NoHardware());
        try
        {
            await model.OpenSignalAsync(await TransferRecord(files)); TransferOptions(model); Assert.True(model.PrepareFrequencyWorkspace());
            var editor = model.FrequencyTransferEditor!; editor.AnalysisMode = 1; editor.ImpactThreshold = "-"; editor.MinimumHz = ""; editor.Responses[0].Included = false;
            var path = files.Path("unfinished.mtproj"); Assert.True(await model.SaveProjectAsync(path), model.ErrorMessage); Assert.True(await model.OpenProjectAsync(path), model.ErrorMessage);
            editor = model.FrequencyTransferEditor!; Assert.Equal("-", editor.ImpactThreshold); Assert.False(editor.Responses[0].Included); Assert.False(editor.CanDetectImpacts);
            Assert.False(model.PrepareFrequencyWorkspace(_ => false)); Assert.Same(editor, model.FrequencyTransferEditor);
            model.RemoveProjectSignal(); Assert.Single(model.ProjectSignalRecords); model.RemoveProjectSignal(_ => false); Assert.Equal(1, model.FrequencyDraftCount);
            model.RemoveProjectSignal(_ => true); Assert.Empty(model.ProjectSignalRecords); Assert.Equal(0, model.FrequencyDraftCount); Assert.Empty(model.CaptureProject().Workbench!.FrequencyDrafts);
        }
        finally { model.DisposeSignals(); }
    });

    [Fact]
    public Task SignalOnlyWorkPositionChannelAndZoomRestoreWithoutModalWorkflow() => OnDispatcher(async () =>
    {
        using var files = new Files(); var model = new MainWindowViewModel(new NoHardware());
        try
        {
            await model.OpenSignalAsync(await files.Record()); model.SelectedSignalChannel = 1; await model.AnalyzeSignalAsync();
            model.SignalTimePlot!.Axes.Single(a => a.Position == AxisPosition.Bottom).Zoom(.2, .7);
            model.SignalTimePlot.Axes.Single(a => a.Position == AxisPosition.Left).Zoom(-.2, .2); model.RememberSignalViewChange();
            var range = model.CaptureProject().Workbench!.SignalViews.Single().Time; model.SelectedTab = 9;
            var path = files.Path("signals.mtproj"); Assert.True(await model.SaveProjectAsync(path), model.ErrorMessage); Assert.True(await model.OpenProjectAsync(path), model.ErrorMessage);
            Assert.Equal(9, model.SelectedTab); Assert.False(model.IsModalWorkflow); Assert.Equal(1, model.SelectedSignalChannel); Assert.False(model.IsDirty);
            Assert.Equal(range, model.CaptureProject().Workbench!.SignalViews.Single().Time);
            model.NewProject(); model.WorkflowIndex = 1; Assert.True(await model.SaveProjectAsync(files.Path("empty.mtproj")), model.ErrorMessage);
            model.NewProject(); Assert.True(await model.OpenProjectAsync(files.Path("empty.mtproj")), model.ErrorMessage); Assert.True(model.IsModalWorkflow); Assert.False(model.IsDirty);
        }
        finally { model.DisposeSignals(); }
    });

    [Theory]
    [InlineData("fingerprint")]
    [InlineData("reference")]
    [InlineData("record")]
    [InlineData("version")]
    public Task CorruptWorkbenchIsRejectedWithoutReplacingCurrentDraft(string mutation) => OnDispatcher(async () =>
    {
        using var files = new Files(); var model = new MainWindowViewModel(new NoHardware());
        try
        {
            await model.OpenSignalAsync(await TransferRecord(files)); TransferOptions(model); Assert.True(model.PrepareFrequencyWorkspace());
            var editor = model.FrequencyTransferEditor!; await model.ComputeSignalTransferAsync(editor);
            var path = files.Path("bad.mtproj"); Assert.True(await model.SaveProjectAsync(path), model.ErrorMessage);
            var root = JsonNode.Parse(await File.ReadAllTextAsync(path))!; var draft = root["workbench"]!["frequencyDrafts"]![0]!;
            if (mutation == "fingerprint") draft["results"]![0]!["fingerprint"] = new string('0', 64);
            if (mutation == "reference") draft["settings"]!["reference"] = 0;
            if (mutation == "record") root["workbench"]!["frequencyRecordId"] = Guid.NewGuid();
            if (mutation == "version") root["version"] = 17;
            await File.WriteAllTextAsync(path, root.ToJsonString()); Assert.False(await model.OpenProjectAsync(path)); Assert.Same(editor, model.FrequencyTransferEditor); Assert.True(editor.HasResults);
        }
        finally { model.DisposeSignals(); }
    });

    [Fact]
    public Task MissingRawKeepsDraftReadableAndOlderProjectsRemainCompatible() => OnDispatcher(async () =>
    {
        using var files = new Files(); var model = new MainWindowViewModel(new NoHardware());
        try
        {
            await model.OpenSignalAsync(await TransferRecord(files)); TransferOptions(model); Assert.True(model.PrepareFrequencyWorkspace());
            await model.ComputeSignalTransferAsync(model.FrequencyTransferEditor!); var path = files.Path("missing.mtproj"); Assert.True(await model.SaveProjectAsync(path), model.ErrorMessage);
            var archived = model.ProjectSignalRecords.Single().FilePath; model.NewProject(); File.Move(archived, archived + ".missing");
            Assert.True(await model.OpenProjectAsync(path), model.ErrorMessage); Assert.True(model.FrequencyTransferEditor!.HasResults); Assert.False(model.FrequencyTransferEditor.CanCompute);
            Assert.Contains("对应原始记录", model.FrequencyTransferEditor.PersistenceSummary); Assert.False(model.IsDirty);
            File.Move(archived + ".missing", archived); await model.OpenProjectSignalAsync(); Assert.True(model.OpenFrequencyForCurrentRecord()); Assert.True(model.FrequencyTransferEditor!.CanCompute);
            var root = JsonNode.Parse(await File.ReadAllTextAsync(path))!.AsObject(); root["version"] = 17; root.Remove("workbench"); await File.WriteAllTextAsync(path, root.ToJsonString());
            Assert.True(await model.OpenProjectAsync(path), model.ErrorMessage); Assert.True(model.ProjectRequiresSaveAs); Assert.Equal(0, model.FrequencyDraftCount);
        }
        finally { model.DisposeSignals(); }
    });

    [Fact]
    public Task MissingCalibrationGivesSpecificPreparationGuidanceAndCancelledSavePreservesDirtyDraft() => OnDispatcher(async () =>
    {
        using var files = new Files(); var model = new MainWindowViewModel(new NoHardware());
        try
        {
            await model.OpenSignalAsync(await files.Record()); Assert.False(model.PrepareFrequencyWorkspace()); Assert.Contains("力通道", model.ErrorMessage); Assert.Equal(0, model.FrequencyDraftCount);
            await model.OpenSignalAsync(await TransferRecord(files)); TransferOptions(model); Assert.True(model.PrepareFrequencyWorkspace());
            var editor = model.FrequencyTransferEditor!; var path = files.Path("cancel.mtproj"); Assert.True(await model.SaveProjectAsync(path), model.ErrorMessage);
            var saved = await File.ReadAllBytesAsync(path); editor.MinimumHz = "unfinished"; using var cancel = new CancellationTokenSource(); cancel.Cancel();
            Assert.False(await model.SaveProjectAsync(path, cancel.Token)); Assert.True(model.IsDirty); Assert.Same(editor, model.FrequencyTransferEditor); Assert.Equal(saved, await File.ReadAllBytesAsync(path));
        }
        finally { model.DisposeSignals(); }
    });
}
