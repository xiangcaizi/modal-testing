using System.Runtime.CompilerServices;
using ModalTesting.Core.Acquisition;

namespace ModalTesting.TestSupport;

// Generated fixture for UI and workflow checks. Does not load NI or expose a product data source.
internal sealed class DeviceCapabilityFixture : IVoltageDeviceProvider
{
    public static VoltageDeviceCapabilities ModuleCapabilities => new(true, 4, 51200d / 31, 51200, null,
        "NI 9234 · 驱动能力已读取：4 路同步输入，使用 ±5 V，1651.613—51200 Hz。实际采样率以任务读回为准。", .002, 5)
    {
        SupportedIepeCurrents = new[] { .002 }, SupportedCouplings = new[] { InputCoupling.DC, InputCoupling.AC },
        SupportsIepeDiagnostics = false, SettleAfterStart = true,
        IepeAvailability = "IEPE 电流选项来自驱动。",
        DiagnosticAvailability = "NI 9234 不提供本软件使用的 IEPE 开路/短路检测接口；可供电采集，线路状态需人工检查。"
    };
    public static VoltageDevice Module(VoltageDeviceCapabilities? capabilities = null, string name = "cDAQ1Mod1") =>
        new(name, "NI 9234", "OFFLINE-FIXTURE", false, Enumerable.Range(0, 4).Select(i => $"{name}/ai{i}"), capabilities ?? ModuleCapabilities);
    public IReadOnlyList<VoltageDevice> Devices { get; set; } = [Module()];
    public VoltageCaptureSettings? LastSettings { get; private set; }
    public int OpenCalls { get; private set; }
    public int DisposeCalls { get; private set; }
    public IReadOnlyList<VoltageDevice> GetDevices() => Devices;
    public IVoltageStream Open(VoltageCaptureSettings settings)
    {
        OpenCalls++; LastSettings = settings;
        return new Stream(this, new(Devices.Single(d => d.Name == settings.DeviceName), settings, 51200d / 12));
    }
    private sealed class Stream(DeviceCapabilityFixture owner, VoltageStreamInfo info) : IVoltageStream
    {
        private bool disposed;
        public VoltageStreamInfo Info => info;
        public IepeDiagnosticSnapshot IepeDiagnostics => IepeDiagnosticSnapshot.Unsupported(info.Settings.Inputs, info.Device.Capabilities.DiagnosticAvailability);
        public async IAsyncEnumerable<RawVoltageBlock> ReadAsync([EnumeratorCancellation] CancellationToken token = default)
        {
            for (var start = 0; start < 1024; start += 256)
            {
                await Task.Delay(1, token);
                yield return new(start, info.Settings.Inputs.Count, Enumerable.Range(start, 256).SelectMany(i =>
                    info.Settings.Inputs.Select((_, c) => .001 * (c + 1) * Math.Sin(2 * Math.PI * 50 * i / info.ActualRateHz))));
            }
        }
        public void Dispose() { if (!disposed) { disposed = true; owner.DisposeCalls++; } }
    }
}
