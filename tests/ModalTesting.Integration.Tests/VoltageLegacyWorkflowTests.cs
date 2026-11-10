using System.IO;
using System.Runtime.CompilerServices;
using ModalTesting.Acquisition;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Projects;
using OxyPlot.Series;

namespace ModalTesting.Integration.Tests;

public sealed class VoltageLegacyWorkflowTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("modal-legacy-voltage-").FullName;
    private sealed class Provider : IVoltageDeviceProvider
    {
        public bool Absent;
        public Exception? EnumerationError;
        public int Opens;
        private readonly VoltageDevice device = new("Dev1", "USB-4431", "OFFLINE-FIXTURE", false, ["Dev1/ai0", "Dev1/ai1"]);
        public IReadOnlyList<VoltageDevice> GetDevices() => EnumerationError is not null ? throw EnumerationError : Absent ? [] : [device];
        public IVoltageStream Open(VoltageCaptureSettings settings) { Opens++; return new Stream(new(device, settings, 4096.25)); }
        private sealed class Stream(VoltageStreamInfo info) : IVoltageStream
        {
            public VoltageStreamInfo Info => info;
            public async IAsyncEnumerable<RawVoltageBlock> ReadAsync([EnumeratorCancellation] CancellationToken cancellationToken = default)
            {
                await Task.Yield(); cancellationToken.ThrowIfCancellationRequested();
                yield return new RawVoltageBlock(0, Enumerable.Range(0, info.Settings.SampleCount).Select(i => new RawVoltageSample(i*.001, -i*.002)));
            }
            public void Dispose() { }
        }
    }

    [Fact]
    public async Task NoDeviceDisablesTheOnlyCaptureEntryAndNoSimulationOrLegacyCaptureApiRemains()
    {
        var provider = new Provider { Absent = true }; var model = new MainWindowViewModel(provider);
        await model.RefreshVoltageDevicesAsync();
        Assert.Contains("未连接", model.VoltageDeviceStatus); Assert.False(model.CanStartSignalRecording);
        Assert.False(model.HasLegacyVoltageRecord); Assert.False(model.HasLegacyImpactRecords);
        await model.StartSignalRecordingAsync(Path.Combine(directory, "absent.mtsignal"));
        Assert.Equal(0, provider.Opens); Assert.Empty(Directory.GetFiles(directory));
        foreach (var member in new[] { "UseSignalDemo", "StartSimulationCommand", "CaptureSimulationAsync", "CaptureVoltageAsync", "VoltageCoupling", "VoltageChannel1", "VoltageChannel2" })
            Assert.Empty(typeof(MainWindowViewModel).GetMember(member));
        Assert.Null(typeof(VoltageRecorder).Assembly.GetType("ModalTesting.Acquisition.SimulatedImpactSource"));
        Assert.Null(typeof(VoltageRecorder).Assembly.GetType("ModalTesting.Acquisition.Signals.DemoSignalSource"));
    }

    [Fact]
    public async Task LegacyVoltageRecordCanBeReadViewedSavedAndClearedWithoutStartingHardware()
    {
        var fixture = new Provider();
        var record = await new VoltageRecorder().CaptureAsync(fixture, new("Dev1", new("Dev1/ai0", InputCoupling.AC), new("Dev1/ai1", InputCoupling.DC), 4096, 256));
        var path = Path.Combine(directory, "legacy.mtproj");
        await new ProjectStore().SaveArchiveAsync(path, new ModalProject(null, null, null, null, null, voltageRecord: record));
        var provider = new Provider { Absent = true }; var model = new MainWindowViewModel(provider);
        Assert.True(await model.OpenProjectAsync(path), model.ErrorMessage);
        Assert.True(model.HasLegacyVoltageRecord); Assert.Equal(5, model.SelectedTab);
        Assert.Contains("Dev1/ai0 · AC", model.VoltageRecordSummary); Assert.Contains("Dev1/ai1 · DC", model.VoltageRecordSummary);
        Assert.Equal(record.Samples, model.VoltageRecord!.Samples);
        var line = Assert.IsType<LineSeries>(model.VoltagePlot!.Series[0]);
        Assert.Equal(255/4096.25, line.Points[^1].X); Assert.Equal(.255, line.Points[^1].Y);
        Assert.True(await model.SaveProjectAsync(Path.Combine(directory, "copy.mtproj")), model.ErrorMessage);
        Assert.Equal(0, provider.Opens);
        model.NewProject(); Assert.False(model.HasLegacyVoltageRecord); Assert.Null(model.VoltagePlot);
    }

    [Fact]
    public async Task DriverEnumerationFailureDoesNotEnableAnAlternativeDataSource()
    {
        var provider = new Provider { EnumerationError = new DllNotFoundException() }; var model = new MainWindowViewModel(provider);
        await model.RefreshVoltageDevicesAsync();
        Assert.True(model.HasError); Assert.Contains("驱动", model.ErrorMessage);
        Assert.False(model.CanStartSignalRecording); Assert.False(model.IsBusy); Assert.Equal(0, provider.Opens);
    }
    public void Dispose() => Directory.Delete(directory, true);
}
