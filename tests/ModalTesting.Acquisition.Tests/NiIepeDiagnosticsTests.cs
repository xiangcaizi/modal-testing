using ModalTesting.Acquisition.NiDaqmx;
using ModalTesting.Acquisition.Signals;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Signals;

namespace ModalTesting.Acquisition.Tests;

public sealed partial class NiDaqmxTests
{
    [Fact]
    public void FaultReaderQueriesEachLatchOnceAndResolvesVirtualNamesToLogicalInputs()
    {
        VoltageInput[] inputs = [new("Dev1/ai2", InputCoupling.AC, excitationAmps: .0021),
            new("Dev1/ai0", InputCoupling.AC, excitationAmps: .0021), new("Dev1/ai1", InputCoupling.DC)];
        var calls = new List<string>();
        var snapshot = NiIepeFaultReader.Read(inputs, 512,
            f => { calls.Add("exists:" + f); return true; },
            f => { calls.Add("channels:" + f); return f == NiIepeFault.OpenCurrentLoop ? " Response " : "Hammer, Response"; },
            v => v == "Response" ? "Dev1/ai2" : "Dev1/ai0");
        Assert.Equal(new[] { "exists:OpenCurrentLoop", "channels:OpenCurrentLoop", "exists:Overcurrent", "channels:Overcurrent" }, calls);
        Assert.Equal(inputs.Select(i => i.PhysicalChannel), snapshot.Channels.Select(c => c.PhysicalChannel));
        Assert.Equal(new[] { IepeLineState.OpenAndShort, IepeLineState.ShortCircuit, IepeLineState.Disabled }, snapshot.Channels.Select(c => c.State));
        Assert.True(snapshot.RequiresStop); Assert.NotNull(snapshot.CheckedUtc); Assert.Equal(512, snapshot.ThroughSample);
    }
    [Fact]
    public void NoFaultDoesNotQueryCachedChannelListsAndDisabledTaskDoesNotQueryHardware()
    {
        var calls = 0;
        var clean = NiIepeFaultReader.Read(PoweredSettings().Inputs, 37, _ => { calls++; return false; },
            _ => throw new Exception("must not read list"), _ => throw new Exception("must not map"));
        Assert.Equal(2, calls); Assert.False(clean.RequiresStop);
        Assert.Equal(IepeLineState.NoFaultDetected, clean.Channels[0].State);
        var disabled = NiIepeFaultReader.Read(Settings().Inputs, 37, _ => throw new Exception("must not query"),
            _ => throw new Exception("must not read list"), _ => throw new Exception("must not map"));
        Assert.All(disabled.Channels, c => Assert.Equal(IepeLineState.Disabled, c.State)); Assert.Null(disabled.CheckedUtc);
    }
    [Theory]
    [InlineData("unsupported")] [InlineData("missing-entry")] [InlineData("empty-list")] [InlineData("wrong-channel")]
    public void FailedOrUnmappableFaultReadNeverBecomesNoFault(string failure)
    {
        var result = NiIepeFaultReader.Read(PoweredSettings().Inputs, 37, f =>
        {
            if (f == NiIepeFault.Overcurrent) return false;
            if (failure == "unsupported") throw new NiDaqmxException("fault", -200452, "not supported");
            if (failure == "missing-entry") throw new EntryPointNotFoundException("missing function");
            return true;
        }, _ => failure == "empty-list" ? "" : "foreign", _ => "Dev1/ai3");
        Assert.True(result.RequiresStop); Assert.Equal(IepeLineState.Unavailable, result.Channels[0].State);
        Assert.NotEmpty(result.Channels[0].Detail); Assert.Equal(IepeLineState.Disabled, result.Channels[1].State);
    }
    [Fact]
    public void PartialQueryFailureRetainsKnownFaultAndUnreadStatus()
    {
        var result = NiIepeFaultReader.Read(PoweredSettings().Inputs, 37,
            f => f == NiIepeFault.OpenCurrentLoop ? throw new IOException("read failed") : true,
            _ => "Dev1/ai0", name => name);
        Assert.Equal(IepeLineState.ShortCircuit, result.Channels[0].State);
        Assert.Contains("开路检测", result.Channels[0].Detail); Assert.True(result.RequiresStop);
    }
    [Theory]
    [InlineData(IepeLineState.OpenCircuit)] [InlineData(IepeLineState.ShortCircuit)] [InlineData(IepeLineState.Unavailable)]
    public async Task FaultBlockIsNotPublishedAndPowerIsDisabledBeforeClear(IepeLineState state)
    {
        var api = PoweredApi(); api.Diagnostics = (inputs, n) => new(inputs.Select(i => new IepeChannelDiagnostic(i.PhysicalChannel,
            i.ExcitationAmps == 0 ? IepeLineState.Disabled : state)), DateTimeOffset.UtcNow, n);
        using var stream = new NiDaqmxDeviceProvider(api, TimeSpan.FromMilliseconds(50), TimeSpan.Zero).Open(PoweredSettings());
        Assert.Equal(IepeLineState.Pending, stream.IepeDiagnostics!.Channels[0].State);
        await using var reader = stream.ReadAsync().GetAsyncEnumerator();
        var error = await Assert.ThrowsAsync<IOException>(async () => await reader.MoveNextAsync());
        Assert.Contains("Dev1/ai0", error.Message); Assert.Contains("本次读取块未保存", error.Message);
        Assert.True(api.Calls.IndexOf("read") < api.Calls.IndexOf("iepe-check"));
        Assert.Equal(state, stream.IepeDiagnostics.Channels[0].State);
        Assert.Equal(new[] { "stop", "power-off", "clear" }, api.Calls.TakeLast(3));
        stream.Dispose(); Assert.Single(api.Calls, c => c == "clear");
    }
    [Fact]
    public async Task LaterFaultPreservesWrittenPrefixAndInterruptionReason()
    {
        var api = PoweredApi(); api.Diagnostics = (inputs, n) => new(inputs.Select(i => new IepeChannelDiagnostic(i.PhysicalChannel,
            i.ExcitationAmps == 0 ? IepeLineState.Disabled : n > 74 ? IepeLineState.OpenCircuit : IepeLineState.NoFaultDetected)), DateTimeOffset.UtcNow, n);
        using var source = new VoltageSignalSource(new NiDaqmxDeviceProvider(api, TimeSpan.FromMilliseconds(50), TimeSpan.Zero).Open(PoweredSettings()));
        var sink = new IepeMemorySink(); var progress = new IepeProgress();
        var outcome = await new ContinuousSignalRecorder().RecordAsync(source, sink, progress);
        Assert.Equal(74, outcome.SampleCount); Assert.Equal(SignalCompletion.Interrupted, outcome.Completion);
        Assert.Contains("Dev1/ai0：检测到开路", sink.Footer!.Message);
        Assert.Equal(new long[] { 0, 37 }, sink.Blocks.Select(b => b.StartSample));
        Assert.Equal(IepeLineState.OpenCircuit, progress.Latest!.IepeDiagnostics!.Channels[0].State);
        Assert.Equal(111, progress.Latest.IepeDiagnostics.ThroughSample);
        Assert.Equal(3, api.Calls.Count(c => c == "iepe-check"));
    }
    [Fact]
    public async Task FaultAndShutdownErrorBothSurviveCleanup()
    {
        var api = PoweredApi(); api.Diagnostics = (inputs,n) => new(inputs.Select(i => new IepeChannelDiagnostic(i.PhysicalChannel,
            i.ExcitationAmps > 0 ? IepeLineState.OpenCircuit : IepeLineState.Disabled)), DateTimeOffset.UtcNow,n);
        api.Before = s => { if (s == "power-off") throw new IOException("power-off failed"); };
        using var stream = new NiDaqmxDeviceProvider(api, TimeSpan.FromMilliseconds(50), TimeSpan.Zero).Open(PoweredSettings());
        await using var reader = stream.ReadAsync().GetAsyncEnumerator();
        var error = await Assert.ThrowsAsync<AggregateException>(async () => await reader.MoveNextAsync());
        Assert.Contains("检测到开路", error.ToString()); Assert.Contains("未能确认 IEPE 已关闭", error.ToString());
        Assert.Equal("clear", api.Calls.Last());
    }
    private sealed class IepeMemorySink : ISignalSink
    {
        public List<RawVoltageBlock> Blocks { get; } = [];
        public SignalFooter? Footer;
        public Task AppendAsync(RawVoltageBlock block) { Blocks.Add(block); return Task.CompletedTask; }
        public Task CompleteAsync(SignalFooter footer) { Footer = footer; return Task.CompletedTask; }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
    private sealed class IepeProgress : IProgress<SignalCaptureProgress>
    {
        public SignalCaptureProgress? Latest;
        public void Report(SignalCaptureProgress value) => Latest = value;
    }
}
