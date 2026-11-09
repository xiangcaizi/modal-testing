using System.IO;
using System.Security.Cryptography;
using System.Windows.Controls;
using System.Windows.Threading;
using ModalTesting.Core.Signals;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Signals;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Fact]
    public Task WindowCloseWaitsForPendingWorkspaceSave() => OnDispatcher(async () =>
    {
        using var files = new Files(); var recording = await files.Record(); var workspace = files.Path("workspace.json");
        var seed = new MainWindowViewModel(new NoHardware());
        await seed.InitializeSignalWorkspaceAsync(workspace); await seed.OpenSignalAsync(recording);
        await seed.FlushSignalWorkspaceAsync(); seed.DisposeSignals();
        var model = new MainWindowViewModel(new NoHardware()); var window = new ModalTesting.Desktop.MainWindow(model);
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously); window.Closed += (_, _) => closed.TrySetResult();
        await model.InitializeSignalWorkspaceAsync(workspace); Assert.False(model.IsDirty); Assert.Empty(model.ProjectSignalRecords);
        model.SignalSegmentLength = "512"; Assert.True(model.HasUnsavedSignalWorkspace); window.Close();
        await closed.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.False(model.HasUnsavedSignalWorkspace);
        Assert.Equal("512", Assert.Single((await new SignalWorkspaceStore(workspace).ReadAsync()).Records).Draft.SegmentLength);
    });

    [Fact]
    public Task WorkspaceRestoresIncompleteDraftBothChannelsAndNoteWithoutResultsOrHardware() => OnDispatcher(async () =>
    {
        using var files = new Files(); var recording = await files.Record(); var workspace = files.Path("workspace.json");
        var original = SHA256.HashData(await File.ReadAllBytesAsync(recording)); var hardware = new NoHardware();
        var first = new MainWindowViewModel(hardware);
        await first.InitializeSignalWorkspaceAsync(workspace);
        try
        {
            Assert.True(await first.OpenSignalAsync(recording));
            first.SignalCalibration!.SensorType = first.SignalCalibration.SensorTypes.Single(x => x.Kind == SignalSensorKind.Force);
            first.SignalCalibration.SensitivityText = "10";
            first.SelectedSignalChannel = 1;
            first.SignalCalibration!.SensorType = first.SignalCalibration.SensorTypes.Single(x => x.Kind == SignalSensorKind.Acceleration);
            first.SignalCalibration.SensitivityText = "1e-"; // Unfinished text must remain editable after restart.
            first.SignalStartSeconds = "0.125"; first.SignalEndSeconds = "1.625"; first.SignalSegmentLength = "1024";
            first.SignalOverlap = 75; first.SignalWindow = first.SignalWindows[1]; first.SignalRemoveMean = false;
            first.SignalCurve = first.SignalCurves[2]; first.SelectedSignalNote = "夹具 B\n尚待补充证书";
            Assert.True(await first.FlushSignalWorkspaceAsync()); Assert.False(first.HasUnsavedSignalWorkspace);
        }
        finally { first.DisposeSignals(); }
        var restored = new MainWindowViewModel(hardware); var view = new SignalAnalysisView { DataContext = restored }; Layout(view);
        try
        {
            await restored.InitializeSignalWorkspaceAsync(workspace); Layout(view); await Dispatcher.Yield(DispatcherPriority.DataBind);
            Assert.Equal(recording, restored.SignalFilePath); Assert.Equal(1, restored.SelectedSignalChannel);
            Assert.Equal("1e-", restored.SignalCalibration!.SensitivityText); Assert.True(restored.SignalCalibration.HasErrors);
            Assert.False(restored.CanAnalyzeSignal); Assert.False(restored.CanSaveSignalRecipe); Assert.False(restored.CanExportSignal);
            Assert.Null(restored.SignalResult); Assert.Contains("待计算", restored.SignalAnalysisSummary);
            Assert.Equal("0.125", restored.SignalStartSeconds); Assert.Equal("1.625", restored.SignalEndSeconds);
            Assert.Equal("1024", restored.SignalSegmentLength); Assert.Equal(75, restored.SignalOverlap);
            Assert.Equal(SignalWindow.Rectangular, restored.SignalWindow.Kind); Assert.False(restored.SignalRemoveMean);
            Assert.Equal(2, restored.SignalCurve.Kind); Assert.Equal("夹具 B\n尚待补充证书", restored.SelectedSignalNote);
            restored.SelectedSignalChannel = 0; Assert.Equal("10", restored.SignalCalibration.SensitivityText);
            Assert.Equal(SignalSensorKind.Force, restored.SignalCalibration.Snapshot().Kind);
            Assert.Equal(0, hardware.OpenCalls); Assert.Equal(original, SHA256.HashData(await File.ReadAllBytesAsync(recording)));
        }
        finally { view.DataContext = null; await restored.FlushSignalWorkspaceAsync(); restored.DisposeSignals(); }
    });

    [Fact]
    public Task RecipeCanBeSavedBeforeComputeAndRelocatedOnlyWithMatchingIdentity() => OnDispatcher(async () =>
    {
        using var files = new Files(); using var others = new Files();
        var recording = await files.Record(); var wrong = await others.Record(); var recipe = files.Path("analysis.json");
        var model = new MainWindowViewModel(new NoHardware()); var view = new SignalAnalysisView { DataContext = model }; Layout(view);
        try
        {
            Assert.True(await model.OpenSignalAsync(recording)); model.SignalSegmentLength = "1024"; model.SignalStartSeconds = "0.25";
            Layout(view); await Dispatcher.Yield(DispatcherPriority.DataBind);
            Assert.Null(model.SignalResult); Assert.True(model.CanSaveSignalRecipe);
            Assert.True(((Button)view.FindName("SaveRecipeBeforeCompute")).IsEnabled); Assert.False(model.CanExportSignal);
            await model.SaveSignalOutputAsync(recipe, "recipe"); Assert.True(File.Exists(recipe));
            var options = (await SignalAnalysisFiles.ReadRecipeAsync(recipe)).Options;
            Assert.True(await model.OpenSignalAsync(wrong)); await model.AnalyzeSignalAsync(); var prior = model.SignalResult;
            var moved = files.Path("moved.mtsignal"); File.Move(recording, moved);
            await model.OpenSignalRecipeAsync(recipe); Assert.True(model.HasPendingSignalRecipe); Assert.Same(prior, model.SignalResult);
            await model.RelinkSignalRecipeAsync(wrong); Assert.True(model.HasError); Assert.True(model.HasPendingSignalRecipe); Assert.Same(prior, model.SignalResult);
            await model.RelinkSignalRecipeAsync(moved); Assert.False(model.HasError, model.ErrorMessage); Assert.False(model.HasPendingSignalRecipe);
            Assert.Null(model.SignalResult); Assert.Equal(moved, model.SignalFilePath);
            await model.AnalyzeSignalAsync(); Assert.Equal(options, model.SignalResult!.Options);
            var newRecipe = files.Path("relocated.json"); await model.SaveSignalOutputAsync(newRecipe, "recipe");
            Assert.Equal("moved.mtsignal", (await SignalAnalysisFiles.ReadRecipeAsync(newRecipe)).RecordingFile);
            Assert.Equal("record.mtsignal", (await SignalAnalysisFiles.ReadRecipeAsync(recipe)).RecordingFile);
        }
        finally { view.DataContext = null; model.DisposeSignals(); }
    });

    [Fact]
    public Task MissingRecentRecordCanBeRelinkedAndRemovedWithoutDeletingDataOrResurrectingEntry() => OnDispatcher(async () =>
    {
        using var files = new Files(); using var others = new Files(); var recording = await files.Record(); var wrong = await others.Record();
        var workspace = files.Path("workspace.json"); var model = new MainWindowViewModel(new NoHardware());
        await model.InitializeSignalWorkspaceAsync(workspace); Assert.True(await model.OpenSignalAsync(recording));
        model.SignalSegmentLength = "512"; model.SelectedSignalNote = "移动测试"; Assert.True(await model.FlushSignalWorkspaceAsync()); model.DisposeSignals();
        var moved = files.Path("moved.mtsignal"); File.Move(recording, moved);
        model = new MainWindowViewModel(new NoHardware());
        try
        {
            await model.InitializeSignalWorkspaceAsync(workspace);
            Assert.False(model.HasSignalRecording); Assert.Contains("文件缺失", model.SelectedSignalRecord!.Details);
            await model.RelinkSelectedSignalAsync(wrong); Assert.True(model.HasError); Assert.False(model.HasSignalRecording);
            await model.RelinkSelectedSignalAsync(moved); Assert.False(model.HasError, model.ErrorMessage);
            Assert.Equal("512", model.SignalSegmentLength); Assert.Equal("移动测试", model.SelectedSignalNote); Assert.Single(model.SignalRecords);
            Assert.Equal(moved, model.SelectedSignalRecord!.Path);
            model.RemoveSelectedSignalRecord(); model.SignalSegmentLength = "1024";
            Assert.Empty(model.SignalRecords); Assert.True(File.Exists(moved)); Assert.True(model.HasSignalRecording);
            Assert.True(await model.FlushSignalWorkspaceAsync()); var saved = await new SignalWorkspaceStore(workspace).ReadAsync();
            Assert.Empty(saved.Records); Assert.Null(saved.ActiveId);
        }
        finally { await model.FlushSignalWorkspaceAsync(); model.DisposeSignals(); }
    });

    [Fact]
    public Task RapidEditsAndRecordSwitchesSaveTheLatestDraftForEachRecord() => OnDispatcher(async () =>
    {
        using var files = new Files(); using var others = new Files(); var a = await files.Record(); var b = await others.Record();
        var workspace = files.Path("workspace.json"); var model = new MainWindowViewModel(new NoHardware());
        try
        {
            await model.InitializeSignalWorkspaceAsync(workspace); await model.OpenSignalAsync(a);
            for (var i = 0; i < 30; i++) model.SignalStartSeconds = (i / 100d).ToString(System.Globalization.CultureInfo.InvariantCulture);
            model.SelectedSignalNote = "A"; await model.OpenSignalAsync(b); model.SignalSegmentLength = "512"; model.SelectedSignalNote = "B";
            Assert.True(await model.FlushSignalWorkspaceAsync()); var state = await new SignalWorkspaceStore(workspace).ReadAsync();
            Assert.Equal(2, state.Records.Length); Assert.Equal("0.29", state.Records.Single(r => r.Path == a).Draft.StartSeconds);
            Assert.Equal("512", state.Records.Single(r => r.Path == b).Draft.SegmentLength);
            await model.OpenSignalAsync(a); Assert.Equal("0.29", model.SignalStartSeconds); Assert.Equal("A", model.SelectedSignalNote);
        }
        finally { await model.FlushSignalWorkspaceAsync(); model.DisposeSignals(); }
    });

    [Fact]
    public Task UnreadableWorkspaceIsPreservedAndWriteFailureRemainsDirtyUntilRetry() => OnDispatcher(async () =>
    {
        using var files = new Files(); var recording = await files.Record(); var workspace = files.Path("workspace.json");
        await File.WriteAllTextAsync(workspace, "{broken"); var model = new MainWindowViewModel(new NoHardware());
        await model.InitializeSignalWorkspaceAsync(workspace); Assert.True(model.HasError);
        await model.OpenSignalAsync(recording); Assert.True(await model.FlushSignalWorkspaceAsync()); model.DisposeSignals();
        Assert.Equal("{broken", await File.ReadAllTextAsync(workspace));
        var target = files.Path("blocked.json"); model = new MainWindowViewModel(new NoHardware());
        try
        {
            await model.InitializeSignalWorkspaceAsync(target); Directory.CreateDirectory(target);
            await model.OpenSignalAsync(recording); Assert.False(await model.FlushSignalWorkspaceAsync()); Assert.True(model.HasUnsavedSignalWorkspace);
            Directory.Delete(target); Assert.True(await model.FlushSignalWorkspaceAsync()); Assert.False(model.HasUnsavedSignalWorkspace);
            Assert.Single((await new SignalWorkspaceStore(target).ReadAsync()).Records);
        }
        finally { model.DisposeSignals(); }
    });
}
