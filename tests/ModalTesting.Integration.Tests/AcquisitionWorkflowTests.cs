using System.IO;
using ModalTesting.Acquisition;
using ModalTesting.Core.Acquisition;
using ModalTesting.Desktop.ViewModels;
using OxyPlot.Series;

namespace ModalTesting.Integration.Tests;

public sealed class AcquisitionWorkflowTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("modal-capture-workflow-").FullName;
    private string FilePath(string name = "capture.mtproj") => Path.Combine(directory, name);

    [Fact]
    public async Task CaptureReviewSaveReopenReplayAndNewFormACompleteWorkflow()
    {
        var model = new MainWindowViewModel();
        await model.CaptureSimulationAsync(false);
        Assert.False(model.HasError, model.ErrorMessage); Assert.Equal(CaptureState.Review, model.CaptureState);
        var record = Assert.Single(model.ImpactRows).Entry.Record;
        Assert.True(model.IsDirty); Assert.Equal(1, model.SelectedTab);
        var forcePoints = Assert.IsType<LineSeries>(model.ForcePlot!.Series[0]).Points;
        Assert.Equal(4096, forcePoints.Count); Assert.Equal(0, forcePoints[256].X);
        Assert.Equal(record.Settings.Force.ToSi(record.Samples[256].ForceVolts), forcePoints[256].Y);
        Assert.Equal(record.Settings.Response.ToSi(record.Samples[256].ResponseVolts), Assert.IsType<LineSeries>(model.ResponsePlot!.Series[0]).Points[256].Y);
        model.AcceptImpactCommand.Execute(null); Assert.Equal(ImpactDecision.Accepted, model.ImpactRows[0].Entry.Decision);
        Assert.True(await model.SaveProjectAsync(FilePath()), model.ErrorMessage);
        await model.ReplaySelectedImpactAsync(false);
        Assert.False(model.IsDirty); Assert.Single(model.ImpactRows); Assert.Same(record, model.ImpactRows[0].Entry.Record);
        model.SelectedScenario = model.Scenarios.Single(s => s.Kind == SimulationScenario.DoubleImpact);
        await model.CaptureSimulationAsync(false);
        Assert.Equal(2, model.ImpactRows.Count); Assert.True(model.SelectedImpact!.Entry.Record.HasPossibleDoubleImpact);
        model.RejectionReason = "第二次敲击"; model.RejectImpactCommand.Execute(null);
        Assert.Equal(ImpactDecision.Rejected, model.SelectedImpact!.Entry.Decision);
        Assert.True(await model.SaveProjectAsync(FilePath()));
        var restored = new MainWindowViewModel(); Assert.True(await restored.OpenProjectAsync(FilePath()), restored.ErrorMessage);
        Assert.Equal(2, restored.ImpactRows.Count); Assert.False(restored.IsDirty); Assert.Equal(1, restored.SelectedTab);
        Assert.Equal(record.Samples, restored.ImpactRows[0].Entry.Record.Samples);
        Assert.Equal("第二次敲击", restored.ImpactRows[1].Entry.Reason);
        await restored.ReplaySelectedImpactAsync(false); Assert.False(restored.HasError, restored.ErrorMessage); Assert.False(restored.IsDirty);
        restored.ResetImpactReviewCommand.Execute(null); Assert.True(restored.IsDirty); Assert.Equal(ImpactDecision.Pending, restored.SelectedImpact!.Entry.Decision);
        restored.NewProject(); Assert.Empty(restored.ImpactRows); Assert.Null(restored.SelectedImpact);
        Assert.Null(restored.ForcePlot); Assert.Null(restored.ResponsePlot); Assert.Equal(CaptureState.Idle, restored.CaptureState);
    }

    [Fact]
    public async Task AppliedConfigurationIsSavedWithoutRecalibratingOlderRecords()
    {
        var model = new MainWindowViewModel(); await model.CaptureSimulationAsync(false);
        var first = model.ImpactRows[0].Entry.Record; await model.SaveProjectAsync(FilePath());
        model.Setup.ForceSensitivity = "20"; Assert.False(model.IsDirty);
        Assert.True(model.ApplyAcquisitionSettings()); Assert.True(model.IsDirty);
        Assert.Same(first, model.ImpactRows[0].Entry.Record);
        Assert.Equal(.01, first.Settings.Force.VoltsPerUnit);
        await model.CaptureSimulationAsync(false);
        Assert.Equal(.02, model.ImpactRows[1].Entry.Record.Settings.Force.VoltsPerUnit);
        Assert.Equal(first.ForcePeakNewtons, model.ImpactRows[1].Entry.Record.ForcePeakNewtons, 10);
        await model.SaveProjectAsync(FilePath()); var reopened = new MainWindowViewModel(); await reopened.OpenProjectAsync(FilePath());
        Assert.Equal("20", reopened.Setup.ForceSensitivity);
        reopened.SelectedImpact = reopened.ImpactRows[0]; await reopened.ReplaySelectedImpactAsync(false);
        Assert.False(reopened.HasError, reopened.ErrorMessage); Assert.False(reopened.IsDirty);
    }

    [Fact]
    public async Task StopBlocksConcurrentOperationsAndPreservesPreviousRecords()
    {
        var model = new MainWindowViewModel(); await model.CaptureSimulationAsync(false); await model.SaveProjectAsync(FilePath());
        var record = model.ImpactRows[0].Entry.Record;
        var capture = model.CaptureSimulationAsync();
        Assert.True(model.IsBusy); Assert.True(model.IsAcquiring); Assert.False(model.CanSaveProject);
        model.NewProject(); Assert.False(model.ApplyAcquisitionSettings());
        Assert.False(await model.SaveProjectAsync(FilePath("blocked.mtproj")));
        Assert.False(await model.OpenProjectAsync(FilePath()));
        await model.CaptureSimulationAsync(false);
        model.CancelAcquisition(); await capture;
        Assert.Equal(CaptureState.Stopped, model.CaptureState); Assert.False(model.IsBusy); Assert.False(model.IsAcquiring);
        Assert.False(model.IsDirty); Assert.Same(record, Assert.Single(model.ImpactRows).Entry.Record);
        await model.CaptureSimulationAsync(false); Assert.Equal(2, model.ImpactRows.Count);
    }

    [Fact]
    public async Task StopAfterTriggerDoesNotAppendPartialRecord()
    {
        var model = new MainWindowViewModel(); var sawRecording = false;
        model.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(model.CaptureState) && model.CaptureState == CaptureState.Recording)
            { sawRecording = true; model.CancelAcquisition(); }
        };
        await model.CaptureSimulationAsync().WaitAsync(TimeSpan.FromSeconds(10));
        Assert.True(sawRecording); Assert.Empty(model.ImpactRows); Assert.Equal(CaptureState.Stopped, model.CaptureState);
        Assert.False(model.IsDirty);
    }

    [Fact]
    public async Task InvalidConfigurationNoTriggerAndBadProjectKeepExistingAnalysisAndRecords()
    {
        var model = new MainWindowViewModel();
        await File.WriteAllTextAsync(FilePath("source.frf"), "100 1 2 Freq Hz Real m/N Imag m/N\n200 3 4");
        await model.ImportAsync(FilePath("source.frf"), _ => null); var frf = model.Data;
        await model.CaptureSimulationAsync(false); var record = model.ImpactRows[0].Entry.Record;
        await model.SaveProjectAsync(FilePath());
        model.Setup.TriggerForce = "NaN"; await model.CaptureSimulationAsync(false);
        Assert.True(model.HasError); Assert.False(model.IsDirty); Assert.Single(model.ImpactRows);
        model.Setup.TriggerForce = "20"; model.SelectedScenario = model.Scenarios.Single(s => s.Kind == SimulationScenario.NoImpact);
        await model.CaptureSimulationAsync(false); Assert.Equal(CaptureState.Faulted, model.CaptureState);
        Assert.Same(record, Assert.Single(model.ImpactRows).Entry.Record); Assert.False(model.IsDirty);
        await File.WriteAllTextAsync(FilePath("bad.mtproj"), "{\"acquisition\":{\"settings\":null}}");
        Assert.False(await model.OpenProjectAsync(FilePath("bad.mtproj")));
        Assert.Same(frf, model.Data); Assert.Same(record, Assert.Single(model.ImpactRows).Entry.Record);
    }

    [Fact]
    public async Task RejectionRequiresReasonAndUndoKeepsRawData()
    {
        var model = new MainWindowViewModel(); await model.CaptureSimulationAsync(false); await model.SaveProjectAsync(FilePath());
        var record = model.ImpactRows[0].Entry.Record;
        model.RejectionReason = " "; model.RejectImpactCommand.Execute(null);
        Assert.True(model.HasError); Assert.False(model.IsDirty); Assert.Equal(ImpactDecision.Pending, model.SelectedImpact!.Entry.Decision);
        model.RejectionReason = "人工拒绝"; model.RejectImpactCommand.Execute(null);
        model.ResetImpactReviewCommand.Execute(null);
        Assert.Same(record, model.SelectedImpact!.Entry.Record); Assert.Equal("", model.SelectedImpact.Entry.Reason);
    }
    public void Dispose() { foreach (var file in Directory.GetFiles(directory)) File.Delete(file); Directory.Delete(directory); }
}
