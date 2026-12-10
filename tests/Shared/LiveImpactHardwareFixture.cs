using System.Runtime.CompilerServices;
using System.IO;
using ModalTesting.Core.Acquisition;

namespace ModalTesting.TestSupport;

// Linked only into integration tests and offline validation. Never a selectable product data source.
public sealed class LiveImpactHardwareFixture : IVoltageDeviceProvider
{
    public SignalImpactFixture.Reader Data { get; init; } = new(12000, [1000, 3000, 5000, 8000]);
    public bool PauseAfterFirst { get; set; }
    public int? PauseBeforeSample { get; set; }
    public bool FailCleanup { get; set; }
    public double? ActualRateHz { get; set; }
    public int BlockDelayMilliseconds { get; set; } = 1;
    public bool PauseOnDispose { get; set; }
    public TaskCompletionSource Disposing { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource ContinueDispose { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public int OpenCalls, DisposeCalls;
    public TaskCompletionSource Paused { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource Continue { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly VoltageDevice device = new("fixture", "LIVE IMPACT TEST FIXTURE", "NOT-MEASURED", false,
        Enumerable.Range(0, 3).Select(i => $"fixture/ai{i}"), new(true, 3, 1000, 102400, null, "Offline test only"));
    public IReadOnlyList<VoltageDevice> GetDevices() => [device];
    public IVoltageStream Open(VoltageCaptureSettings settings)
    { OpenCalls++; return new Stream(this, new(device, settings, ActualRateHz ?? settings.RequestedRateHz + .125)); }
    private sealed class Stream(LiveImpactHardwareFixture owner, VoltageStreamInfo info) : IVoltageStream
    {
        public VoltageStreamInfo Info => info;
        public async IAsyncEnumerable<RawVoltageBlock> ReadAsync([EnumeratorCancellation] CancellationToken token = default)
        {
            var paused = false;
            for (var start = 0; start < owner.Data.SampleCount; start += 137)
            {
                if ((owner.PauseAfterFirst || owner.PauseBeforeSample.HasValue) && !paused && start >= (owner.PauseBeforeSample ?? 2200))
                { paused = true; owner.Paused.TrySetResult(); await owner.Continue.Task.WaitAsync(token); }
                await Task.Delay(owner.BlockDelayMilliseconds, token);
                yield return new(start, 3, Enumerable.Range(start, (int)Math.Min(137, owner.Data.SampleCount - start)).SelectMany(i => owner.Data.Values.Select(c => c[i])));
            }
        }
        public void Dispose()
        {
            owner.DisposeCalls++;
            if (owner.PauseOnDispose)
            {
                owner.Disposing.TrySetResult();
                if (!owner.ContinueDispose.Task.Wait(TimeSpan.FromSeconds(20))) throw new IOException("test cleanup gate timed out");
            }
            if (owner.FailCleanup) throw new IOException("injected cleanup failure");
        }
    }
}
