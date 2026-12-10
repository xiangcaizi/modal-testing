using ModalTesting.Acquisition.NiDaqmx;
using ModalTesting.Acquisition.Signals;
using ModalTesting.Core.Acquisition;

namespace ModalTesting.Acquisition.Tests;

public sealed partial class NiDaqmxTests
{
    private static VoltageCaptureSettings Settings(int count = 256) => new("Dev1",
        new("Dev1/ai0", InputCoupling.DC), new("Dev1/ai1", InputCoupling.AC), 4096, count);
    private static VoltageDevice Device(string product = "USB-4431", bool simulated = false) =>
        new("Dev1", product, "FIXTURE", simulated, new[] { "Dev1/ai0", "Dev1/ai1", "Dev1/ai2", "Dev1/ai3" });
    private sealed class Api : INiDaqmxApi
    {
        public List<string> Calls { get; } = new();
        public List<VoltageInput> Inputs { get; } = new();
        public List<VoltageInput> ConfiguredInputs { get; } = new();
        public List<VoltageInput> DisabledInputs { get; } = new();
        public IReadOnlyList<VoltageDevice> Devices = new[] { Device() };
        public Action<string>? Before;
        public double Rate = 4096.25;
        public uint Ready = 37;
        public bool ShortRead, NonFinite;
        public Func<IReadOnlyList<VoltageInput>, long, IepeDiagnosticSnapshot>? Diagnostics;
        private int index;
        private readonly List<VoltageInput> activeInputs = [];
        private void Call(string name) { Calls.Add(name); Before?.Invoke(name); }
        public IReadOnlyList<VoltageDevice> GetDevices() { Call("devices"); return Devices; }
        public nint CreateTask() { Call("create"); index = 0; activeInputs.Clear(); return 42; }
        public void CreateInput(nint task, VoltageInput input)
        {
            Call(input.PhysicalChannel);
            var number = int.Parse(input.PhysicalChannel.Split("ai")[1]);
            if (activeInputs.Any(i => int.Parse(i.PhysicalChannel.Split("ai")[1]) >= number))
                throw new NiDaqmxException("电压输入", -200618, "Physical AI channels must be created in ascending order.");
            Inputs.Add(input); activeInputs.Add(input);
        }
        public void ConfigureInput(nint task, VoltageInput input, VoltageDeviceCapabilities capabilities)
        { Assert.Contains(input, activeInputs); ConfiguredInputs.Add(input); Call("configure:" + input.PhysicalChannel); }
        public void ConfigureClock(nint task, double rateHz, ulong bufferSamples)
        { Call("clock"); Assert.Equal(4096, rateHz); Assert.True(bufferSamples >= rateHz); }
        public void Commit(nint task) => Call("commit");
        public double GetActualRate(nint task) { Call("rate"); return Rate; }
        public void VerifyInput(nint task, VoltageInput input, VoltageDeviceCapabilities capabilities) => Call("verify:" + input.PhysicalChannel);
        public void Start(nint task) => Call("start");
        public uint Available(nint task) { Call("available"); return Ready; }
        public int Read(nint task, int count, double[] buffer)
        {
            Call("read"); Assert.InRange(count, 1, 4096); Assert.Equal(count * activeInputs.Count, buffer.Length);
            for (var i = 0; i < count; i++, index++)
                for (var c = 0; c < activeInputs.Count; c++)
                {
                    var physical = int.Parse(activeInputs[c].PhysicalChannel.Split("ai")[1]);
                    buffer[i * activeInputs.Count + c] = index * ((physical % 2 == 0 ? 1 : -1) * (physical + 1) * .001);
                }
            if (NonFinite) buffer[0] = double.NaN;
            return ShortRead ? count - 1 : count;
        }
        public void Stop(nint task) => Call("stop");
        public IepeDiagnosticSnapshot ReadIepeDiagnostics(nint task, IReadOnlyList<VoltageInput> inputs, long throughSample)
        {
            Call("iepe-check");
            return Diagnostics?.Invoke(inputs, throughSample) ?? new(inputs.Select(i => new IepeChannelDiagnostic(i.PhysicalChannel,
                i.ExcitationAmps > 0 ? IepeLineState.NoFaultDetected : IepeLineState.Disabled)), DateTimeOffset.UtcNow, throughSample);
        }
        public void DisableExcitation(nint task, IReadOnlyList<VoltageInput> inputs)
        {
            Assert.All(inputs, input => Assert.Contains(input, activeInputs));
            DisabledInputs.AddRange(inputs); Call("power-off");
        }
        public void Clear(nint task) => Call("clear");
    }
    private static NiDaqmxDeviceProvider Provider(Api api) => new(api, TimeSpan.FromMilliseconds(40));

    private static VoltageCaptureSettings PoweredSettings() => new("Dev1",
        new("Dev1/ai0", InputCoupling.AC, excitationAmps: .0021), new("Dev1/ai1", InputCoupling.DC), 4096, 256);
    private static Api PoweredApi() => new() { Devices = [new("Dev1", "USB-4431", "TEST", false,
        ["Dev1/ai0", "Dev1/ai1"], new(true, 2, 1000, 102400, null, "fixture", .0021))] };

    [Fact]
    public async Task IepeWaitsBeforeSamplingAndCancellationExplicitlyPowersOff()
    {
        var api = PoweredApi(); using var stream = Provider(api).Open(PoweredSettings());
        using var stop = new CancellationTokenSource();
        await using var reader = stream.ReadAsync(stop.Token).GetAsyncEnumerator();
        var pending = reader.MoveNextAsync().AsTask();
        Assert.False(pending.IsCompleted); Assert.DoesNotContain("start", api.Calls);
        stop.Cancel(); await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
        Assert.Equal(new[] { "power-off", "clear" }, api.Calls.TakeLast(2));
        Assert.Single(api.Calls, c => c == "power-off");
    }
    [Fact]
    public async Task IepeNormalStopRetainsRequestedPowerInMetadataAndDisablesBeforeClear()
    {
        var api = PoweredApi(); using var stream = Provider(api).Open(PoweredSettings());
        await foreach (var block in stream.ReadAsync()) { Assert.Equal(0, block.StartSample); break; }
        Assert.Equal(.0021, stream.Info.Settings.Channel1.ExcitationAmps);
        Assert.Equal(0, stream.Info.Settings.Channel2.ExcitationAmps);
        Assert.Equal(new[] { "stop", "power-off", "clear" }, api.Calls.TakeLast(3));
    }
    [Theory] [InlineData("commit")] [InlineData("verify:Dev1/ai0")] [InlineData("clock")]
    [InlineData("configure:Dev1/ai0")] [InlineData("configure:Dev1/ai1")]
    public void FailedConfigurationStillDisablesExcitation(string stage)
    {
        var api = PoweredApi(); api.Before = s => { if (s == stage) throw new IOException(stage); };
        Assert.Throws<IOException>(() => Provider(api).Open(PoweredSettings()));
        Assert.Equal(new[] { "power-off", "clear" }, api.Calls.TakeLast(2));
        Assert.Equal(new[] { PoweredSettings().Channel1 }, api.DisabledInputs);
    }
    [Theory] [InlineData("Dev1/ai0")] [InlineData("Dev1/ai1")]
    public void FailedChannelCreationDoesNotAttemptPowerConfigurationOrCleanupForMissingChannels(string stage)
    {
        var api = PoweredApi(); api.Before = s => { if (s == stage) throw new NiDaqmxException(stage, -200618, "fixture"); };
        var error = Assert.Throws<NiDaqmxException>(() => Provider(api).Open(PoweredSettings()));
        Assert.Equal(-200618, error.Code);
        Assert.Empty(api.ConfiguredInputs); Assert.Empty(api.DisabledInputs);
        Assert.DoesNotContain("commit", api.Calls); Assert.DoesNotContain("power-off", api.Calls);
        Assert.Single(api.Calls, call => call == "clear");
    }
    [Fact]
    public void ReversedPoweredChannelsKeepPerInputConditioningAndAreDisabledBeforeClear()
    {
        var api = PoweredApi(); var settings = new VoltageCaptureSettings("Dev1",
            new("Dev1/ai1", InputCoupling.AC, excitationAmps: .0021), new("Dev1/ai0", InputCoupling.DC), 4096, 256);
        using (var stream = Provider(api).Open(settings)) Assert.Equal(settings, stream.Info.Settings);
        Assert.Equal(new[] { settings.Channel2, settings.Channel1 }, api.Inputs);
        Assert.Equal(api.Inputs, api.ConfiguredInputs);
        Assert.Equal(new[] { settings.Channel1 }, api.DisabledInputs);
        Assert.Equal(new[] { "power-off", "clear" }, api.Calls.TakeLast(2));
    }
    [Fact]
    public void IepeShutdownFailureIsReportedButTaskIsStillCleared()
    {
        var api = PoweredApi(); api.Before = s => { if (s == "power-off") throw new IOException("fixture"); };
        var stream = Provider(api).Open(PoweredSettings());
        var error = Assert.Throws<AggregateException>(() => stream.Dispose());
        Assert.Contains("未能确认 IEPE 已关闭", error.ToString()); Assert.Equal("clear", api.Calls.Last());
        stream.Dispose(); Assert.Single(api.Calls, s => s == "clear");
    }
    [Fact]
    public void UnsupportedPowerDoesNotCreateNativeTask()
    {
        var api = new Api(); Assert.Throws<NotSupportedException>(() => Provider(api).Open(PoweredSettings()));
        Assert.DoesNotContain("create", api.Calls);
    }
    [Theory] [InlineData(10200, .0021, 10045, true)] [InlineData(10230, .0021, 10045, false)]
    [InlineData(10200, 0, 10045, false)] [InlineData(10200, .0021, 10050, false)] [InlineData(10200, double.NaN, 10045, false)]
    public void ReadbackMustMatchExcitationSourceCurrentAndCoupling(int source, double current, int coupling, bool valid)
    {
        var action = () => NiDaqmxNativeApi.ValidateInputReadback(PoweredSettings().Channel1, -10, 10, coupling, source, current);
        if (valid) action(); else Assert.Throws<IOException>(action);
    }
    [Theory] [InlineData(10230, 0, true)] [InlineData(10200, 0, false)]
    [InlineData(10230, .0021, false)] [InlineData(10230, double.NaN, false)]
    public void ShutdownReadbackMustConfirmSourceOffAndZeroCurrent(int source, double current, bool valid)
    {
        var action = () => NiDaqmxNativeApi.ValidateExcitationOff(source, current);
        if (valid) action(); else Assert.Throws<IOException>(action);
    }

    [Theory] [InlineData(1)] [InlineData(2)] [InlineData(3)] [InlineData(4)]
    public async Task VariableChannelTaskCreatesAscendingInputsButPublishesRequestedOrderAcrossBlocks(int count)
    {
        var device = new VoltageDevice("Dev1", "USB-4431", "TEST", false, Enumerable.Range(0, 4).Select(i => $"Dev1/ai{i}"),
            new(true, 4, 1000, 102400, null, "fixture capabilities"));
        var api = new Api { Devices = new[] { device } }; var order = new[] { 3, 1, 0, 2 }.Take(count).ToArray();
        var settings = new VoltageCaptureSettings("Dev1", order.Select(c => new VoltageInput($"Dev1/ai{c}", InputCoupling.DC)).ToArray(), 4096, 256);
        using (var stream = Provider(api).Open(settings))
        {
            Assert.Equal(settings, stream.Info.Settings);
            using var source = new VoltageSignalSource(stream);
            Assert.Equal(settings.Inputs.Select(i => i.PhysicalChannel), source.Header.Channels.Select(c => c.PhysicalChannel));
            var blocks = 0;
            await foreach (var block in source.ReadAsync())
            {
                Assert.Equal(count, block.ChannelCount); Assert.Equal(37, block.SampleCount);
                Assert.Equal(blocks * 37, block.StartSample);
                for (var i = 0; i < block.SampleCount; i++)
                    for (var c = 0; c < count; c++)
                        Assert.Equal((block.StartSample + i) * ((order[c] % 2 == 0 ? 1 : -1) * (order[c] + 1) * .001), block.Value(i, c));
                if (++blocks == 3) break;
            }
        }
        Assert.Equal(order.Order().Select(c => settings.Inputs.Single(i => i.PhysicalChannel == $"Dev1/ai{c}")), api.Inputs);
        Assert.Single(api.Calls, s => s == "clear"); Assert.Single(api.Calls, s => s == "stop");
    }
    [Fact]
    public async Task SwappedHammerAndAccelerometerInputsKeepRecordingSamplesPairedWithTheirMetadata()
    {
        var api = new Api(); var settings = new VoltageCaptureSettings("Dev1",
            new("Dev1/ai1", InputCoupling.AC), new("Dev1/ai0", InputCoupling.DC), 4096, 521);
        var record = await new VoltageRecorder().CaptureAsync(Provider(api), settings);
        Assert.Equal(settings, record.Info.Settings);
        Assert.Equal(Enumerable.Range(0, 521).Select(i => new RawVoltageSample(-i * .002, i * .001)), record.Samples);
        Assert.Equal(new[] { settings.Channel2, settings.Channel1 }, api.Inputs);
        Assert.Equal(api.Inputs, api.ConfiguredInputs);
    }
    [Fact]
    public void ExceedingCapabilitiesIsRejectedBeforeCreatingNativeTask()
    {
        var api = new Api(); var settings = new VoltageCaptureSettings("Dev1", new[] { 0, 1, 2 }.Select(c => new VoltageInput($"Dev1/ai{c}", InputCoupling.DC)).ToArray(), 4096, 256);
        Assert.Throws<ArgumentException>(() => Provider(api).Open(settings)); Assert.DoesNotContain("create", api.Calls);
    }

    [Fact]
    public async Task ChannelsStayPairedAndCommittedActualRateIsNotRounded()
    {
        var api = new Api(); var settings = Settings(521);
        var record = await new VoltageRecorder().CaptureAsync(Provider(api), settings);
        Assert.Equal(settings, record.Info.Settings); Assert.Equal(4096.25, record.Info.ActualRateHz);
        Assert.Equal(521 / 4096.25, record.DurationSeconds); Assert.Equal(520 / 4096.25, record.TimeSeconds(520));
        Assert.Equal(Enumerable.Range(0, 521).Select(i => new RawVoltageSample(i * .001, -i * .002)), record.Samples);
        Assert.Equal(new[] { settings.Channel1, settings.Channel2 }, api.Inputs);
        Assert.True(api.Calls.IndexOf("commit") < api.Calls.IndexOf("rate"));
        Assert.True(api.Calls.IndexOf("verify:Dev1/ai1") < api.Calls.IndexOf("start"));
        Assert.Equal(new[] { "stop", "clear" }, api.Calls.TakeLast(2));
        Assert.Single(api.Calls, c => c == "clear");
        var again = await new VoltageRecorder().CaptureAsync(Provider(api), settings);
        Assert.Equal(record.Samples, again.Samples); Assert.NotEqual(record.Id, again.Id);
    }

    [Theory]
    [InlineData("Dev1/ai0")] [InlineData("Dev1/ai1")] [InlineData("clock")] [InlineData("commit")]
    [InlineData("verify:Dev1/ai0")] [InlineData("verify:Dev1/ai1")] [InlineData("rate")]
    [InlineData("start")] [InlineData("available")] [InlineData("read")]
    public async Task EveryTaskFailureClearsOnceAndNextAttemptCanSucceed(string stage)
    {
        var api = new Api { Before = s => { if (s == stage) throw new NiDaqmxException(stage, -123, "fixture"); } };
        var error = await Assert.ThrowsAsync<NiDaqmxException>(() => new VoltageRecorder().CaptureAsync(Provider(api), Settings()));
        Assert.Equal(-123, error.Code); Assert.Equal("clear", api.Calls.Last());
        Assert.Single(api.Calls, c => c == "clear");
        Assert.Equal(stage is "start" or "available" or "read", api.Calls.Contains("stop"));
        api.Before = null;
        Assert.Equal(256, (await new VoltageRecorder().CaptureAsync(Provider(api), Settings())).Samples.Count);
    }

    [Theory]
    [InlineData("create")] [InlineData("devices")]
    public async Task FailureBeforeHandleOwnershipDoesNotClearAnUnknownTask(string stage)
    {
        var api = new Api { Before = s => { if (s == stage) throw new IOException("fixture"); } };
        await Assert.ThrowsAsync<IOException>(() => new VoltageRecorder().CaptureAsync(Provider(api), Settings()));
        Assert.DoesNotContain("clear", api.Calls);
    }

    [Theory]
    [InlineData("empty")] [InlineData("simulated")] [InlineData("other-product")]
    public async Task MissingOrUnsupportedDevicesNeverStartATask(string scenario)
    {
        var api = new Api { Devices = scenario == "empty" ? Array.Empty<VoltageDevice>() :
            new[] { scenario == "other-product" ? new VoltageDevice("Dev1", "Other", "FIXTURE", false, ["Dev1/ai0", "Dev1/ai1"], VoltageDeviceCapabilities.Unsupported) : Device(simulated: true) } };
        await Assert.ThrowsAnyAsync<Exception>(() => new VoltageRecorder().CaptureAsync(Provider(api), Settings()));
        Assert.DoesNotContain("create", api.Calls);
    }

    [Fact]
    public async Task WaitingForDataCanBeCancelledAndTimeoutReleasesTask()
    {
        var api = new Api { Ready = 0 };
        using var cancellation = new CancellationTokenSource();
        api.Before = s => { if (s == "available") cancellation.Cancel(); };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new VoltageRecorder().CaptureAsync(Provider(api), Settings(), cancellation.Token));
        Assert.Equal(new[] { "stop", "clear" }, api.Calls.TakeLast(2));
        api.Before = null;
        await Assert.ThrowsAsync<TimeoutException>(() => new VoltageRecorder().CaptureAsync(Provider(api), Settings()).WaitAsync(TimeSpan.FromSeconds(2)));
        Assert.Equal(2, api.Calls.Count(s => s == "clear"));
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public async Task CancellationBeforeOpenOrDuringReadNeverReturnsRecord(bool duringRead)
    {
        var api = new Api(); using var cancellation = new CancellationTokenSource();
        if (!duringRead) cancellation.Cancel();
        else api.Before = s => { if (s == "read") cancellation.Cancel(); };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new VoltageRecorder().CaptureAsync(Provider(api), Settings(), cancellation.Token));
        if (duringRead) Assert.Equal(new[] { "stop", "clear" }, api.Calls.TakeLast(2)); else Assert.Empty(api.Calls);
    }

    [Theory]
    [InlineData("short")] [InlineData("nonfinite")] [InlineData("rate")]
    public async Task InvalidDriverOutputIsNotSaved(string defect)
    {
        var api = new Api { ShortRead = defect == "short", NonFinite = defect == "nonfinite", Rate = defect == "rate" ? double.NaN : 4096.25 };
        await Assert.ThrowsAnyAsync<Exception>(() => new VoltageRecorder().CaptureAsync(Provider(api), Settings()));
        Assert.Equal("clear", api.Calls.Last());
    }

    [Fact]
    public async Task EarlyReaderExitAndUnusedSessionDisposeReleaseTask()
    {
        var api = new Api(); var provider = Provider(api);
        using (var stream = provider.Open(Settings())) { await foreach (var block in stream.ReadAsync()) { Assert.Equal(0, block.StartSample); break; } }
        Assert.Single(api.Calls, c => c == "clear");
        using (provider.Open(Settings())) { }
        Assert.Equal(2, api.Calls.Count(c => c == "clear")); Assert.Single(api.Calls, c => c == "stop");
    }

    [Fact]
    public async Task ASecondReaderCannotStartOrDisposeTheActiveTask()
    {
        var api = new Api(); using var stream = Provider(api).Open(Settings());
        await using var first = stream.ReadAsync().GetAsyncEnumerator(); Assert.True(await first.MoveNextAsync());
        await using var second = stream.ReadAsync().GetAsyncEnumerator();
        await Assert.ThrowsAsync<InvalidOperationException>(async () => await second.MoveNextAsync());
        Assert.DoesNotContain("clear", api.Calls); Assert.True(await first.MoveNextAsync());
        Assert.Equal(37, first.Current.StartSample);
    }

    [Fact]
    public async Task StopFailureStillClearsAndDoesNotPublishAnApparentlySuccessfulRecord()
    {
        var api = new Api { Before = s => { if (s == "stop") throw new IOException("stop failed"); } };
        await Assert.ThrowsAsync<AggregateException>(() => new VoltageRecorder().CaptureAsync(Provider(api), Settings()));
        Assert.Equal("clear", api.Calls.Last()); Assert.Single(api.Calls, c => c == "clear");
    }

    [Fact]
    public async Task ReadAndCleanupFailuresAreBothReported()
    {
        var api = new Api { Before = s => { if (s is "read" or "stop" or "clear") throw new IOException(s); } };
        var error = await Assert.ThrowsAsync<AggregateException>(() => new VoltageRecorder().CaptureAsync(Provider(api), Settings()));
        Assert.Equal(new[] { "read", "stop", "clear" }, error.Flatten().InnerExceptions.Select(e => e.Message));
    }
}
