using System.IO;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using ModalTesting.Acquisition.Signals;
using ModalTesting.Core.Signals;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Numerics.Signals;
using ModalTesting.Storage.Signals;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Fact]
    public Task ChangingSourceRequiresExplicitRebindingAndOfflineEditingKeepsSavedInputs() => OnDispatcher(async () =>
    {
        using var files = new Files(); var model = FixtureHardware.CreateModel();
        try
        {
            var original = model.SignalCaptureSetup;
            var configured = new SignalSetup(original.Id, original.Revision + 1,
                original.Channels.Select((c, i) => c with { InputChannel = $"Absent/ai{i}" }).ToArray());
            Assert.True(model.ApplySignalSetup(configured));
            var device = model.SelectedVoltageDevice; model.SelectedVoltageDevice = null;
            Assert.Equal(configured.Channels, model.CreateSignalSetupEditor().Snapshot().Channels);
            model.SelectedVoltageDevice = device;
            Assert.Throws<ArgumentException>(() => model.CreateSignalSetupEditor().Snapshot());
            var path = files.Path("must-not-start.mtsignal"); await model.StartSignalRecordingAsync(path);
            Assert.False(model.CanStartSignalRecording); Assert.Contains("重新绑定", model.SignalCaptureSetupError);
            Assert.False(File.Exists(path));
        }
        finally { model.DisposeSignals(); }
    });

    private static SignalSetup ConfigureChannels(MainWindowViewModel model, int count)
    {
        var editor = model.CreateSignalSetupEditor();
        while (editor.Channels.Count < count) editor.AddChannel();
        while (editor.Channels.Count > count) editor.RemoveChannel();
        for (var i = 0; i < count; i++)
        {
            var c = editor.Channels[i]; c.Name = $"Sensor channel {i}"; c.SensorName = $"Sensor {i}";
            c.Calibration.SensorType = c.Calibration.SensorTypes.Single(t => t.Kind == SignalSensorKind.Force); c.Calibration.SensitivityText = (10 + i).ToString();
        }
        // Reorder whole bindings, never just display labels or calibration arrays.
        editor.SelectedChannel = editor.Channels[^1]; for (var i = 1; i < count; i++) editor.MoveChannel(-1);
        var setup = editor.Snapshot(); Assert.True(model.ApplySignalSetup(setup)); return setup;
    }

    [Theory] [InlineData(1)] [InlineData(4)] [InlineData(16)]
    public Task LiveCaptureAllChannelsSurviveReorderingAndReopenWithIndependentUnits(int count) => OnDispatcher(async () =>
    {
        using var files = new Files(); var model = FixtureHardware.CreateModel(rate: "4096");
        try
        {
            var setup = ConfigureChannels(model, count); var path = files.Path("multi.mtsignal");
            var capture = model.StartSignalRecordingAsync(path); await Task.Delay(1300);
            if (count > 4) { model.SelectedSignalPreviewGroup = 3; Assert.True(model.HasMultipleSignalPreviewGroups); }
            model.StopSignalOperation(); await capture; Assert.False(model.HasError, model.ErrorMessage);
            Assert.Equal(count, model.SignalChannels.Count); using var reader = await SignalFileReader.OpenAsync(path);
            await model.RefreshSignalViewportAsync(0, reader.DurationSeconds, 500);
            Assert.Equal(count, model.SignalTimePlot!.Series.Count);
            await model.RefreshSignalViewportAsync(.1, .11, 500);
            Assert.Equal(count, model.SignalTimePlot.Series.Count);
            Assert.Contains("原始样本", model.SignalWaveformDetail);
            var hash = SHA256.HashData(await File.ReadAllBytesAsync(path));
            for (var c = 0; c < count; c++)
            {
                var physical = int.Parse(setup.Channels[c].InputChannel!.AsSpan("fixture/ai".Length));
                var raw = await reader.ReadChannelAsync(c, 19, 11);
                Assert.Equal(Enumerable.Range(19, 11).Select(i => DemoSignalSource.Value(physical, i / 4096d)), raw);
                Assert.Equal(setup.Channels[c].Id, reader.Header.Configuration!.ForPhysicalChannel($"fixture/ai{physical}").Id);
                model.SelectedSignalChannel = c; model.SignalSegmentLength = "4096"; model.SignalEndSeconds = "1";
                Assert.True(model.CanAnalyzeSignal, model.SignalSettingsError + model.SignalEndError);
                await model.AnalyzeSignalAsync(); Assert.False(model.HasError, model.ErrorMessage);
                var frequency = physical < 2 ? 128 : 32 + 16 * physical;
                var amplitude = physical == 0 ? 1 : physical == 1 ? .6 : .2 + .03 * physical;
                var scale = 1000 / (10d + (count == 1 ? 0 : physical));
                Assert.Equal(amplitude * scale, model.SignalResult!.Spectrum[frequency].FftPeakAmplitude, 8);
                var meanSquare = (amplitude * amplitude + (physical == 0 ? .16 : 0)) / 2 * scale * scale;
                Assert.Equal(meanSquare, model.SignalResult.Spectrum.Sum(p => p.PowerDensity), 7);
                Assert.Equal(Math.Sqrt(meanSquare + (physical == 0 ? .0625 * scale * scale : 0)), model.SignalResult.Statistics.Rms, 8);
                var wave = await new SignalWaveformReader().ReadAsync(reader, c, 19, 11, 32);
                Assert.Equal(raw, wave.Points.Select(p => p.Value));
            }
            Assert.Equal(hash, SHA256.HashData(await File.ReadAllBytesAsync(path)));
        }
        finally { model.StopSignalOperation(); model.DisposeSignals(); }
    });

    [Theory] [InlineData(1)] [InlineData(4)] [InlineData(16)]
    public Task MultichannelRecipesRegionsDraftAndProjectRestoreTheSameBindings(int count) => OnDispatcher(async () =>
    {
        using var files = new Files(); var model = FixtureHardware.CreateModel();
        var restored = FixtureHardware.CreateModel();
        try
        {
            await model.InitializeSignalWorkspaceAsync(files.Path("workspace.json")); var setup = ConfigureChannels(model, count);
            var path = files.Path("offline.mtsignal"); var order = setup.Channels.Select(c => int.Parse(c.InputChannel!.AsSpan("fixture/ai".Length))).ToArray();
            using (var source = new DemoSignalSource(4096, false, 8192, order))
            await using (var writer = await SignalFileWriter.CreateAsync(path, source.Header.WithSetup(setup)))
            { await foreach (var block in source.ReadAsync()) await writer.AppendAsync(block); await writer.CompleteAsync(new(8192, DateTimeOffset.UtcNow, SignalCompletion.Stopped, "")); }
            Assert.True(await model.OpenSignalAsync(path)); model.SelectedSignalChannel = count - 1;
            model.SignalCalibration!.SensitivityText = "123"; model.SignalSegmentLength = "4096";
            var recipe = files.Path("recipe.json"); await model.SaveSignalOutputAsync(recipe, "recipe"); Assert.False(model.HasError, model.ErrorMessage);
            AddRegion(model, "A", 0, 1); AddRegion(model, "B", 1, 2); await model.ComputeSignalRegionsAsync(); Assert.False(model.HasError, model.ErrorMessage);
            var collection = files.Path("regions.mtsignalset"); await model.SaveSignalRegionsAsync(collection); Assert.False(model.HasError, model.ErrorMessage);
            var project = files.Path("project.mtproj"); Assert.True(await model.SaveProjectAsync(project));
            Assert.True(await restored.OpenProjectAsync(project)); Assert.Equal(setup.Channels, restored.SignalCaptureSetup.Channels);
            await restored.OpenSignalRecipeAsync(recipe); Assert.False(restored.HasError, restored.ErrorMessage);
            Assert.Equal(count - 1, restored.SelectedSignalChannel); Assert.Equal(123, restored.SignalCalibration!.Snapshot().Sensitivity);
            await restored.OpenSignalRegionsAsync(collection); Assert.False(restored.HasError, restored.ErrorMessage);
            await restored.ComputeSignalRegionsAsync(); Assert.Equal(2, restored.SignalRegions.Count); Assert.NotNull(restored.SignalComparisonPlot);
            await model.FlushSignalWorkspaceAsync(); model.DisposeSignals();
            await restored.InitializeSignalWorkspaceAsync(files.Path("workspace.json")); Assert.False(restored.HasError, restored.ErrorMessage);
            Assert.Equal(count - 1, restored.SelectedSignalChannel); Assert.Equal(123, restored.SignalCalibration!.Snapshot().Sensitivity);
            Assert.Equal(4, (int)JsonNode.Parse(await File.ReadAllTextAsync(files.Path("workspace.json")))!["version"]!);
            var json = JsonNode.Parse(await File.ReadAllTextAsync(recipe))!; json["version"] = 2;
            await File.WriteAllTextAsync(recipe, json.ToJsonString());
            await Assert.ThrowsAsync<FormatException>(() => SignalAnalysisFiles.ReadRecipeAsync(recipe));
        }
        finally { model.DisposeSignals(); await restored.FlushSignalWorkspaceAsync(); restored.DisposeSignals(); }
    });
}
