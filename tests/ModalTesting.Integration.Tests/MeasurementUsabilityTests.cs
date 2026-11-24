using ModalTesting.Desktop.ViewModels;
using ModalTesting.TestSupport;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Fact] public Task ResolutionSelectionTracksRateAndPreservesValidCustomInput() => OnDispatcher(() =>
    {
        var model = new MainWindowViewModel(new NoHardware()) { VoltageRate = "4096", LiveImpactPreTrigger = "2048" };
        try
        {
            model.LiveImpactResolutionSamples = 8192;
            Assert.Equal("8192", model.LiveImpactLength);
            Assert.Equal("0.5 Hz · 2 秒", model.LiveImpactResolutions.Single(r => r.Samples == 8192).Label);
            model.VoltageRate = "8192";
            Assert.Equal("1 Hz · 1 秒", model.LiveImpactResolutions.Single(r => r.Samples == 8192).Label);
            model.LiveImpactResolutionSamples = 1024;
            Assert.Equal("512", model.LiveImpactPreTrigger);
            model.LiveImpactLength = "16384";
            Assert.Equal(16384, model.LiveImpactResolutionSamples);
            model.VoltageRate = "-";
            Assert.Empty(model.LiveImpactResolutions);
            model.LiveImpactResolutionSamples = null;
            Assert.Equal("16384", model.LiveImpactLength);
        }
        finally { model.DisposeSignals(); }
        return Task.CompletedTask;
    });

    [Fact] public Task MeasurementLabelsKeepRecordingAndResponseIdentityAfterReopening() => OnDispatcher(async () =>
    {
        using var files = new Files(); var hardware = new LiveImpactHardwareFixture(); var model = await LiveImpactModel(hardware);
        var reopened = new MainWindowViewModel(new NoHardware());
        try
        {
            await model.StartSignalRecordingAsync(files.Path("本次桌面.mtsignal"));
            var editor = model.FrequencyTransferEditor!;
            Assert.True(editor.HasResults, model.ErrorMessage);
            editor.ResultIndex = 1;
            model.EnterModalFromFrequency();
            var selected = model.CurrentMeasurement!.Id;
            Assert.Equal(editor.Results[1].Fingerprint, model.CurrentSignalTransfer!.Spectrum.Fingerprint);
            Assert.Contains("本次桌面", model.SelectedMeasurement!.DisplayLabel);
            Assert.Contains(editor.Header.Channels[editor.Results[1].Source.ResponseChannel].PhysicalChannel, model.SelectedMeasurement.DisplayLabel);
            Assert.Equal(model.Measurements.Count, model.Measurements.Select(m => m.DisplayLabel).Distinct().Count());
            var labels = model.Measurements.ToDictionary(m => m.Id, m => m.DisplayLabel);
            var count = model.Measurements.Count;
            model.EnterModalFromFrequency();
            Assert.Equal(count, model.Measurements.Count);
            Assert.True(await model.SaveProjectAsync(files.Path("本次.mtproj")), model.ErrorMessage);
            Assert.True(await reopened.OpenProjectAsync(files.Path("本次.mtproj")), reopened.ErrorMessage);
            Assert.Equal(selected, reopened.CurrentMeasurement!.Id);
            Assert.All(reopened.Measurements, m => Assert.Equal(labels[m.Id], m.DisplayLabel));
        }
        finally { model.DisposeSignals(); reopened.DisposeSignals(); }
    });
}
