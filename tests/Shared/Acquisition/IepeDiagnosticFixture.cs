using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Signals;
using System.Runtime.CompilerServices;
using System.IO;

namespace ModalTesting.TestSupport;

/// <summary>Offline lifecycle/UI fixture. Never loads DAQmx or enumerates real devices.</summary>
internal sealed class IepeDiagnosticFixture : IVoltageDeviceProvider
{
    private readonly VoltageDevice device = new("DevFixture", "USB-4431", "OFFLINE-IEPE", false,
        ["DevFixture/ai0", "DevFixture/ai1", "DevFixture/ai2", "DevFixture/ai3"], new(true, 4, 1000, 102400, null, "Offline fixture", .0021));
    public IepeLineState State = IepeLineState.NoFaultDetected;
    public int FaultAfterBlocks { get; set; }
    public int DelayMilliseconds { get; set; } = 20;
    public bool MissingDiagnostic { get; set; }
    public bool FailCleanup { get; set; }
    public Stream? LastStream;
    public IReadOnlyList<VoltageDevice> GetDevices() => [device];
    public IVoltageStream Open(VoltageCaptureSettings settings) => LastStream = new(this, new(device, settings, settings.RequestedRateHz));
    public sealed class Stream(IepeDiagnosticFixture owner, VoltageStreamInfo info) : IVoltageStream
    {
        public VoltageStreamInfo Info { get; } = info;
        public IepeDiagnosticSnapshot? IepeDiagnostics { get; private set; } = IepeDiagnosticSnapshot.Pending(info.Settings.Inputs);
        public int DisposeCount { get; private set; }
        public async IAsyncEnumerable<RawVoltageBlock> ReadAsync([EnumeratorCancellation] CancellationToken token = default)
        {
            try
            {
                for (var i = 0; ; i++)
                {
                    await Task.Delay(owner.DelayMilliseconds, token);
                    var state = i >= owner.FaultAfterBlocks ? owner.State : IepeLineState.NoFaultDetected;
                    IepeDiagnostics = owner.MissingDiagnostic ? null : new(Info.Settings.Inputs.Select(input => new IepeChannelDiagnostic(input.PhysicalChannel,
                        input.ExcitationAmps == 0 ? IepeLineState.Disabled : state,
                        state == IepeLineState.Unavailable && input.ExcitationAmps > 0 ? "驱动状态读取失败（离线故障注入）" : "")), DateTimeOffset.UtcNow, (i+1)*256L);
                    if (IepeDiagnostics?.RequiresStop == true) throw new IOException("IEPE 线路检测：" + IepeDiagnostics.ProblemDescription + "；故障读取块未保存。");
                    yield return new(i * 256L, Info.Settings.Inputs.Count, Enumerable.Range(0, 256).SelectMany(j =>
                        Info.Settings.Inputs.Select((_, c) => Math.Sin(2*Math.PI*128*(i*256L+j)/Info.ActualRateHz) * .001 * (c+1))));
                }
            }
            finally { Dispose(); }
        }
        public void Dispose()
        {
            if (DisposeCount > 0) return;
            DisposeCount++;
            if (owner.FailCleanup) throw new IOException("未能确认 IEPE 已关闭（离线故障注入）。");
        }
    }
    public static SignalSetup Setup(SignalSetup original) => new(original.Id, original.Revision+1,
        original.Channels.Select((c,i) => c with { Name = i == 0 ? "加速度计" : "力锤", InputChannel = i == 0 ? "DevFixture/ai2" : "DevFixture/ai0",
            Input = new SignalInputConditioning(InputCoupling.AC, .0021) }).ToArray());
}
