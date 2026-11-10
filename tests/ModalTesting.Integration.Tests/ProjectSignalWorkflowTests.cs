using System.IO;
using ModalTesting.Acquisition.Signals;
using ModalTesting.Core.Signals;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Projects;
using ModalTesting.Storage.Signals;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Fact]
    public Task DeletingMeasurementPreservesProjectSignalAndRawFiles() => OnDispatcher(async () =>
    {
        using var files = new Files(); var model = new MainWindowViewModel(new NoHardware());
        try
        {
            var path = await files.Record(); var bytes = await File.ReadAllBytesAsync(path);
            Assert.True(await model.OpenSignalAsync(path)); await model.AnalyzeSignalAsync();
            var result = model.SignalResult; var project = files.Path("delete-measurement.mtproj");
            Assert.True(await model.SaveProjectAsync(project), model.ErrorMessage);
            var archive = Assert.Single(model.ProjectSignalRecords).FilePath;
            Assert.True(model.DeleteCurrentMeasurement(_ => true));
            Assert.Single(model.ProjectSignalRecords); Assert.Same(result, model.SignalResult); Assert.True(model.HasSignalRecording);
            Assert.Equal(bytes, await File.ReadAllBytesAsync(path)); Assert.Equal(bytes, await File.ReadAllBytesAsync(archive));
            Assert.True(await model.SaveProjectAsync(project), model.ErrorMessage);
            Assert.Single((await new ProjectStore().ReadFileAsync(project)).Signals!.Records);
        }
        finally { model.DisposeSignals(); }
    });

    private static async Task<string> ProjectFixture(Files files, MainWindowViewModel model, string name, int channels = 2)
    {
        var setup = ConfigureChannels(model, channels);
        var path = files.Path(name + ".mtsignal");
        var inputs = setup.Channels.Select(c => int.Parse(c.InputChannel!.AsSpan("fixture/ai".Length))).ToArray();
        using var source = new DemoSignalSource(4096, false, 8192, inputs);
        await using var writer = await SignalFileWriter.CreateAsync(path, source.Header.WithSetup(setup));
        await foreach (var block in source.ReadAsync()) await writer.AppendAsync(block);
        await writer.CompleteAsync(new(8192, DateTimeOffset.UtcNow, SignalCompletion.Stopped, ""));
        return path;
    }

    [Theory] [InlineData(1)] [InlineData(4)] [InlineData(16)]
    public Task ProjectSaveReopenRestoresSignalsUnitsRegionsAndAnalysisWithoutWorkspace(int channels) => OnDispatcher(async () =>
    {
        using var files = new Files(); var model = FixtureHardware.CreateModel();
        var restored = new MainWindowViewModel(new NoHardware());
        try
        {
            var input = await ProjectFixture(files, model, "原始记录", channels);
            Assert.True(await model.OpenSignalAsync(input)); model.SelectedSignalChannel = channels - 1;
            model.SignalEndSeconds = "1"; model.SignalSegmentLength = "4096"; model.SelectedSignalNote = "试验 A";
            AddRegion(model, "前一秒", 0, 1); AddRegion(model, "后一秒", 1, 2);
            await model.ComputeSignalRegionsAsync(); await model.AnalyzeSignalAsync(); Assert.False(model.HasError, model.ErrorMessage);
            var result = model.SignalResult!; var project = files.Path("试验.mtproj");
            Assert.True(await model.SaveProjectAsync(project), model.ErrorMessage); Assert.False(model.IsDirty);
            var archive = model.ProjectSignalRecords[0].FilePath;
            Assert.NotEqual(input, archive); Assert.True(File.Exists(archive));
            model.DisposeSignals(); File.Delete(input);
            Assert.True(await restored.OpenProjectAsync(project), restored.ErrorMessage);
            Assert.False(restored.IsDirty); Assert.Equal("原始记录.mtsignal", restored.SignalRecordTitle);
            Assert.Equal(channels - 1, restored.SelectedSignalChannel); Assert.Equal(2, restored.SignalRegions.Count);
            Assert.Equal("试验 A", restored.SelectedSignalNote); Assert.NotNull(restored.SignalResult);
            Assert.Equal(result.Options, restored.SignalResult!.Options); Assert.Equal(result.Statistics, restored.SignalResult.Statistics);
            Assert.Equal(result.Spectrum, restored.SignalResult.Spectrum); Assert.Equal(channels, restored.SignalChannels.Count);
            // A metadata-only save must not invalidate the displayed result or rewrite the raw archive.
            var timestamp = File.GetLastWriteTimeUtc(archive); var shown = restored.SignalResult;
            Assert.True(await restored.SaveProjectAsync(project), restored.ErrorMessage);
            Assert.Same(shown, restored.SignalResult); Assert.Equal(timestamp, File.GetLastWriteTimeUtc(archive));
        }
        finally { model.DisposeSignals(); restored.DisposeSignals(); }
    });

    [Fact]
    public Task MissingRecordCanBeRelinkedOnlyToTheSameContentAndThenArchivedAgain() => OnDispatcher(async () =>
    {
        using var files = new Files(); var model = new MainWindowViewModel(new NoHardware());
        try
        {
            var original = await files.Record(); Assert.True(await model.OpenSignalAsync(original));
            await model.AnalyzeSignalAsync(); var project = files.Path("missing.mtproj"); Assert.True(await model.SaveProjectAsync(project), model.ErrorMessage);
            var archived = model.ProjectSignalRecords[0].FilePath; model.NewProject(); File.Delete(archived);
            Assert.True(await model.OpenProjectAsync(project), model.ErrorMessage); Assert.Single(model.ProjectSignalRecords);
            Assert.False(model.HasSignalRecording); Assert.Contains("缺失", model.ProjectSignalSummary);
            var before = await File.ReadAllBytesAsync(project); Assert.False(await model.SaveProjectAsync(project)); Assert.Equal(before, await File.ReadAllBytesAsync(project));
            var wrong = files.Path("wrong.mtsignal"); await File.WriteAllTextAsync(wrong, "not a signal");
            await model.OpenProjectSignalAsync(wrong); Assert.True(model.HasError); Assert.False(model.HasSignalRecording);
            await model.OpenProjectSignalAsync(original); Assert.False(model.HasError, model.ErrorMessage);
            Assert.NotNull(model.SignalResult); Assert.True(model.IsDirty);
            Assert.True(await model.SaveProjectAsync(project), model.ErrorMessage); Assert.True(File.Exists(archived));
        }
        finally { model.DisposeSignals(); }
    });

    [Fact]
    public Task NewProjectsKeepRecentHistorySeparateAndProjectDraftWinsOverLocalCache() => OnDispatcher(async () =>
    {
        using var files = new Files(); var model = new MainWindowViewModel(new NoHardware());
        var restored = new MainWindowViewModel(new NoHardware());
        try
        {
            var workspace = files.Path("workspace.json"); await model.InitializeSignalWorkspaceAsync(workspace);
            var input = await files.Record(); Assert.True(await model.OpenSignalAsync(input));
            model.SelectedSignalChannel = 1; model.SignalSegmentLength = "1024";
            var project = files.Path("draft.mtproj"); Assert.True(await model.SaveProjectAsync(project), model.ErrorMessage);
            model.SignalSegmentLength = "2048"; model.SelectedSignalNote = "未保存到工程";
            await model.FlushSignalWorkspaceAsync(); model.DisposeSignals();
            await restored.InitializeSignalWorkspaceAsync(workspace); Assert.Empty(restored.ProjectSignalRecords); Assert.False(restored.IsDirty);
            Assert.Equal("2048", restored.SignalSegmentLength);
            Assert.True(await restored.OpenProjectAsync(project), restored.ErrorMessage);
            Assert.Equal("1024", restored.SignalSegmentLength); Assert.Equal("", restored.SelectedSignalNote);
            restored.NewProject(); Assert.False(restored.HasSignalRecording); Assert.Empty(restored.ProjectSignalRecords); Assert.NotEmpty(restored.SignalRecords);
            Assert.True(await restored.SaveProjectAsync(files.Path("empty.mtproj")), restored.ErrorMessage);
            Assert.Null((await new ProjectStore().ReadFileAsync(files.Path("empty.mtproj"))).Signals);
        }
        finally { await model.FlushSignalWorkspaceAsync(); model.DisposeSignals(); await restored.FlushSignalWorkspaceAsync(); restored.DisposeSignals(); }
    });

    [Fact]
    public Task LaterSignalEditsRemainDirtyAfterSaveAndUnfinishedDraftCanBeSaved() => OnDispatcher(async () =>
    {
        using var files = new Files(); var model = new MainWindowViewModel(new NoHardware()); var restored = new MainWindowViewModel(new NoHardware());
        try
        {
            Assert.True(await model.OpenSignalAsync(await files.Record())); var project = files.Path("draft.mtproj");
            var save = model.SaveProjectAsync(project); model.SignalCurve = model.SignalCurves[2]; Assert.True(await save, model.ErrorMessage);
            Assert.True(model.IsDirty); Assert.Equal(2, model.ProjectSignalRecords[0].Value.Record.Draft.Curve);
            Assert.True(await model.SaveProjectAsync(project), model.ErrorMessage); Assert.False(model.IsDirty);
            model.SignalStartSeconds = "1e-"; Assert.True(await model.SaveProjectAsync(project), model.ErrorMessage);
            Assert.True(await restored.OpenProjectAsync(project), restored.ErrorMessage);
            Assert.Equal("1e-", restored.SignalStartSeconds); Assert.Equal(2, restored.SignalCurve.Kind); Assert.Null(restored.SignalResult);
        }
        finally { model.DisposeSignals(); restored.DisposeSignals(); }
    });

    [Fact]
    public Task SameIdentityWithDifferentSamplesCannotReplaceArchivedDataThroughRecipe() => OnDispatcher(async () =>
    {
        using var files = new Files(); var model = new MainWindowViewModel(new NoHardware());
        try
        {
            var input = await files.Record(); Assert.True(await model.OpenSignalAsync(input)); await model.AnalyzeSignalAsync();
            Assert.True(await model.SaveProjectAsync(files.Path("archive.mtproj")), model.ErrorMessage);
            var before = model.SignalResult; var changed = files.Path("changed.mtsignal");
            using (var source = await SignalFileReader.OpenAsync(input))
            await using (var writer = await SignalFileWriter.CreateAsync(changed, source.Header))
            {
                for (var i = 0; i < 8; i++) await writer.AppendAsync(new(i * 1024, 2, Enumerable.Repeat(9d, 2048)));
                await writer.CompleteAsync(source.Footer);
            }
            var recipe = files.Path("changed.json");
            await SignalAnalysisFiles.SaveRecipeAsync(recipe, changed, before!.Footer.SampleCount, before.Header, before.Footer, before.Options);
            await model.OpenSignalRecipeAsync(recipe);
            Assert.True(model.HasError); Assert.Same(before, model.SignalResult);
            Assert.Contains("摘要", model.ErrorMessage); Assert.False(model.IsDirty);
            model.SelectedProjectSignal = model.ProjectSignalRecords[0]; await model.OpenProjectSignalAsync(changed);
            Assert.True(model.HasError); Assert.Same(before, model.SignalResult);
        }
        finally { model.DisposeSignals(); }
    });
}
