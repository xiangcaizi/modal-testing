using System.IO;
using System.Runtime.CompilerServices;
using ModalTesting.Core.Acquisition;
using ModalTesting.Desktop.ViewModels;
using OxyPlot.Series;

namespace ModalTesting.Integration.Tests;

public sealed class VoltageWorkflowTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("modal-voltage-workflow-").FullName;
    private string FilePath => Path.Combine(directory, "voltage.mtproj");
    private sealed class Provider : IVoltageDeviceProvider
    {
        public bool Absent, Wait, Fail, Gap, EndEarly;
        public Exception? EnumerationError;
        public int Opens, Disposes;
        public TaskCompletionSource Reading = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly VoltageDevice device = new("Dev1", "USB-4431", "OFFLINE-FIXTURE", false, new[] { "Dev1/ai0", "Dev1/ai1" });
        public IReadOnlyList<VoltageDevice> GetDevices() => EnumerationError is not null ? throw EnumerationError :
            Absent ? Array.Empty<VoltageDevice>() : new[] { device };
        public IVoltageStream Open(VoltageCaptureSettings settings) { Opens++; return new Stream(this, new(device, settings, 4096.25)); }
        private sealed class Stream(Provider owner, VoltageStreamInfo info) : IVoltageStream
        {
            public VoltageStreamInfo Info => info;
            public async IAsyncEnumerable<RawVoltageBlock> ReadAsync([EnumeratorCancellation] CancellationToken cancellationToken = default)
            {
                owner.Reading.TrySetResult();
                if (owner.Wait) await Task.Delay(Timeout.Infinite, cancellationToken);
                if (owner.Fail) throw new IOException("offline disconnect");
                if (owner.EndEarly) yield break;
                for (var index = 0; index < info.Settings.SampleCount; index += 128)
                    yield return new RawVoltageBlock(index + (owner.Gap ? 1 : 0), Enumerable.Range(index, Math.Min(128, info.Settings.SampleCount - index))
                        .Select(i => new RawVoltageSample(i * .001, -i * .002)));
            }
            public void Dispose() => owner.Disposes++;
        }
    }

    [Fact]
    public async Task DeviceAbsentDisablesCaptureWithoutChangingProjectOrSimulation()
    {
        var provider = new Provider { Absent = true }; var model = new MainWindowViewModel(provider);
        await model.RefreshVoltageDevicesAsync();
        Assert.Contains("未连接", model.VoltageDeviceStatus); Assert.False(model.CaptureVoltageCommand.CanExecute(null));
        Assert.False(model.IsDirty); Assert.False(model.HasError); Assert.Null(model.VoltageRecord);
        await model.CaptureSimulationAsync(false); Assert.Single(model.ImpactRows); Assert.Equal(0, provider.Opens);
    }

    [Fact]
    public async Task CapturePlotSaveReopenAndNewPreserveVoltageWithoutCreatingImpactRecords()
    {
        var provider = new Provider(); var model = new MainWindowViewModel(provider) { VoltageCount = "256" };
        await model.RefreshVoltageDevicesAsync(); await model.CaptureVoltageAsync();
        Assert.False(model.HasError, model.ErrorMessage); Assert.Equal(5, model.SelectedTab); Assert.True(model.IsDirty);
        Assert.Equal(1, provider.Disposes); Assert.Empty(model.ImpactRows); Assert.Null(model.Spectra);
        var record = model.VoltageRecord!; Assert.Equal(4096.25, record.Info.ActualRateHz);
        var line = Assert.IsType<LineSeries>(model.VoltagePlot!.Series[0]);
        Assert.Equal(255 / 4096.25, line.Points[255].X); Assert.Equal(.255, line.Points[255].Y);
        Assert.True(await model.SaveProjectAsync(FilePath), model.ErrorMessage);
        var restored = new MainWindowViewModel(new Provider { Absent = true });
        Assert.True(await restored.OpenProjectAsync(FilePath), restored.ErrorMessage);
        Assert.Equal(record.Samples, restored.VoltageRecord!.Samples); Assert.Equal(record.Info.Settings, restored.VoltageRecord.Info.Settings);
        Assert.Equal(5, restored.SelectedTab); Assert.False(restored.IsDirty); Assert.Null(restored.SelectedVoltageDevice);
        await restored.CaptureSimulationAsync(false); Assert.Same(restored.VoltageRecord, restored.CaptureProject().VoltageRecord);
        restored.NewProject(); Assert.Null(restored.VoltageRecord); Assert.Null(restored.VoltagePlot);
    }

    [Theory]
    [InlineData("disconnect")] [InlineData("gap")] [InlineData("end")]
    public async Task FailureLeavesPriorRecordAndSavedStateIntact(string failure)
    {
        var provider = new Provider(); var model = new MainWindowViewModel(provider) { VoltageCount = "256" };
        await model.RefreshVoltageDevicesAsync(); await model.CaptureVoltageAsync(); await model.SaveProjectAsync(FilePath);
        var original = model.VoltageRecord;
        provider.Fail = failure == "disconnect"; provider.Gap = failure == "gap"; provider.EndEarly = failure == "end";
        await model.CaptureVoltageAsync();
        Assert.True(model.HasError); Assert.Same(original, model.VoltageRecord); Assert.False(model.IsDirty);
        Assert.Equal(2, provider.Disposes); Assert.False(model.IsBusy);
    }

    [Fact]
    public async Task StopWaitsForCleanupBlocksProjectOperationsAndAllowsRestart()
    {
        var provider = new Provider(); var model = new MainWindowViewModel(provider) { VoltageCount = "256" };
        await model.RefreshVoltageDevicesAsync(); await model.CaptureVoltageAsync(); await model.SaveProjectAsync(FilePath);
        var record = model.VoltageRecord;
        provider.Wait = true; provider.Reading = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var running = model.CaptureVoltageAsync(); await provider.Reading.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(model.IsVoltageCapturing); Assert.True(model.IsBusy); Assert.False(model.CanSaveProject);
        model.NewProject(); await model.CaptureVoltageAsync(); Assert.False(await model.OpenProjectAsync(FilePath));
        Assert.False(await model.SaveProjectAsync(FilePath)); Assert.False(model.StartSimulationCommand.CanExecute(null));
        model.CancelVoltage(); await running.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.False(model.IsBusy); Assert.False(model.IsVoltageCapturing); Assert.Same(record, model.VoltageRecord);
        Assert.False(model.IsDirty); Assert.Equal(2, provider.Disposes);
        provider.Wait = false; await model.CaptureVoltageAsync(); Assert.NotSame(record, model.VoltageRecord);
    }

    [Fact]
    public async Task DriverFailureAndInvalidSettingsAreActionableAndDoNotOpenTasks()
    {
        var provider = new Provider { EnumerationError = new DllNotFoundException() }; var model = new MainWindowViewModel(provider);
        await model.RefreshVoltageDevicesAsync(); Assert.Contains("驱动", model.ErrorMessage); Assert.False(model.IsBusy);
        provider.EnumerationError = null; await model.RefreshVoltageDevicesAsync();
        model.VoltageChannel2 = model.VoltageChannel1; await model.CaptureVoltageAsync();
        Assert.True(model.HasError); Assert.Equal(0, provider.Opens);
        model.VoltageChannel2 = "Dev1/ai1"; model.VoltageRate = "NaN"; await model.CaptureVoltageAsync();
        Assert.True(model.HasError); Assert.Equal(0, provider.Opens);
    }
    public void Dispose() { foreach (var file in Directory.GetFiles(directory)) File.Delete(file); Directory.Delete(directory); }
}
