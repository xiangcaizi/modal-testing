using System.IO;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Signals;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Signals;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Fact]
    public Task PowerEditorIsExplicitPerChannelAndPreservesCalibrationIdentity() => OnDispatcher(() =>
    {
        var setup = SignalSetup.VoltagePair();
        var editor = new SignalSetupEditorModel(setup, ["Dev1/ai0", "Dev1/ai1"], iepeCurrentAmps: .0021);
        Assert.All(editor.Channels, c => Assert.Equal(0, c.ExcitationAmps));
        editor.Channels[0].ExcitationAmps = .0021;
        Assert.Equal(InputCoupling.AC, editor.Channels[0].Coupling);
        var saved = editor.Snapshot(); Assert.Equal(.0021, saved.Channels[0].Input!.ExcitationAmps);
        Assert.Null(saved.Channels[1].Input);
        editor.MoveChannel(1); Assert.Equal(.0021, editor.Snapshot().Channels[1].Input!.ExcitationAmps);
        editor.Channels[1].Coupling = InputCoupling.DC; Assert.Throws<ArgumentException>(() => editor.Snapshot());
        var unsupported = new SignalSetupEditorModel(saved, ["fixture/ai0", "fixture/ai1"]);
        Assert.True(unsupported.Channels[0].HasErrors); Assert.Throws<ArgumentException>(() => unsupported.Snapshot());
        unsupported.Channels[0].ExcitationAmps = 0; Assert.Equal(0, unsupported.Snapshot().Channels[0].Input!.ExcitationAmps);
        return Task.CompletedTask;
    });

    [Fact]
    public Task ContinuousCapturePassesChannelPowerToProviderAndFreezesActualMetadata() => OnDispatcher(async () =>
    {
        using var files = new Files(); var provider = new IepeFixtureProvider(); var model = new MainWindowViewModel(provider);
        try
        {
            await model.RefreshVoltageDevicesAsync(); model.SelectedVoltageDevice = model.VoltageDevices.Single();
            var editor = model.CreateSignalSetupEditor(); editor.Channels[0].ExcitationAmps = .0021;
            editor.Channels[1].Coupling = InputCoupling.AC;
            Assert.True(model.ApplySignalSetup(editor.Snapshot()));
            var path = files.Path("iepe.mtsignal"); await model.StartSignalRecordingAsync(path);
            Assert.False(model.HasError, model.ErrorMessage); Assert.NotNull(provider.Settings);
            Assert.Equal(.0021, provider.Settings.Channel1.ExcitationAmps); Assert.Equal(0, provider.Settings.Channel2.ExcitationAmps);
            using var reader = await SignalFileReader.OpenAsync(path);
            Assert.Equal(.0021, reader.Header.Configuration!.Setup.Channels[0].Input!.ExcitationAmps);
            Assert.Contains("IEPE 2.1", model.SignalRecordedChannelDetails);
            var current = model.SignalCaptureSetup;
            model.ApplySignalSetup(new(current.Id, current.Revision + 1, current.Channels.Select(c => c with { Input = new(InputCoupling.AC, .004) }).ToArray()));
            await model.StartSignalRecordingAsync(files.Path("invalid.mtsignal"));
            Assert.False(model.CanStartSignalRecording); Assert.Contains("IEPE 4 mA", model.SignalCaptureSetupError);
            Assert.False(File.Exists(files.Path("invalid.mtsignal"))); Assert.Equal(1, provider.OpenCalls);
        }
        finally { model.DisposeSignals(); }
    });

    private sealed class IepeFixtureProvider : IVoltageDeviceProvider
    {
        private readonly VoltageDevice device = new("Dev1", "USB-4431", "FIXTURE", false,
            ["Dev1/ai0", "Dev1/ai1"], new(true, 2, 1000, 102400, null, "Offline fixture", .0021));
        public VoltageCaptureSettings? Settings; public int OpenCalls;
        public IReadOnlyList<VoltageDevice> GetDevices() => [device];
        public IVoltageStream Open(VoltageCaptureSettings settings) { Settings = settings; OpenCalls++; return new FixtureStream(new(device, settings, 4096)); }
        private sealed class FixtureStream(VoltageStreamInfo info) : IVoltageStream
        {
            public VoltageStreamInfo Info => info;
            public async IAsyncEnumerable<RawVoltageBlock> ReadAsync([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
            {
                await Task.Yield(); cancellationToken.ThrowIfCancellationRequested();
                yield return new RawVoltageBlock(0, 2, new double[512]);
            }
            public void Dispose() { }
        }
    }
}
