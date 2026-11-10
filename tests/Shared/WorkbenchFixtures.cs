using System.Runtime.CompilerServices;
using ModalTesting.Acquisition;
using ModalTesting.Acquisition.Signals;
using ModalTesting.Core.Acquisition;
using ModalTesting.Storage.Signals;

namespace ModalTesting.Desktop.ViewModels;

// Linked only into test/validation assemblies. None of these generators ship with the desktop application.
internal static class WorkbenchFixtures
{
    private sealed class Scenario { public SimulationScenario Value; }
    private static readonly ConditionalWeakTable<MainWindowViewModel, Scenario> scenarios = new();
    public static void SetFixtureScenario(this MainWindowViewModel model, SimulationScenario value) => scenarios.GetOrCreateValue(model).Value = value;
    public static async Task CaptureFixtureAsync(this MainWindowViewModel model, bool paced = true, CancellationToken cancellationToken = default)
    {
        if (!model.ApplyAcquisitionSettings()) return;
        await model.RunCaptureAsync(new SimulatedImpactSource(model.Setup.ToSettings(), scenarios.GetOrCreateValue(model).Value, paced), null, cancellationToken);
    }
}

internal sealed class FixtureHardware : IVoltageDeviceProvider
{
    private readonly VoltageDevice device = new("fixture", "DEVELOPMENT FIXTURE", "NOT-MEASURED", false,
        Enumerable.Range(0, 16).Select(i => $"fixture/ai{i}"), new(true, 16, 1000, 102400, null, "Developer test fixture"));
    public IReadOnlyList<VoltageDevice> GetDevices() => [device];
    public IVoltageStream Open(VoltageCaptureSettings settings) => new Stream(new(device, settings, settings.RequestedRateHz));
    public static MainWindowViewModel CreateModel(ISignalSpaceProbe? spaceProbe = null, string rate = "4096")
    {
        var model = new MainWindowViewModel(new FixtureHardware(), spaceProbe) { VoltageRate = rate };
        // Construction precedes visual binding; do not block an STA continuation on its own dispatcher.
        var context = SynchronizationContext.Current;
        try { SynchronizationContext.SetSynchronizationContext(null); model.RefreshVoltageDevicesAsync().GetAwaiter().GetResult(); }
        finally { SynchronizationContext.SetSynchronizationContext(context); }
        return model;
    }
    private sealed class Stream(VoltageStreamInfo info) : IVoltageStream
    {
        public VoltageStreamInfo Info => info;
        private readonly DemoSignalSource samples = new(info.ActualRateHz, channels: info.Settings.Inputs.Select(i => int.Parse(i.PhysicalChannel.AsSpan("fixture/ai".Length))).ToArray());
        public IAsyncEnumerable<RawVoltageBlock> ReadAsync(CancellationToken cancellationToken = default) => samples.ReadAsync(cancellationToken);
        public void Dispose() => samples.Dispose();
    }
}
