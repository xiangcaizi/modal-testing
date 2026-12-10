using ModalTesting.Acquisition.NiDaqmx;
using ModalTesting.Core.Acquisition;

namespace ModalTesting.Acquisition.Tests;

public sealed partial class NiDaqmxTests
{
    private static double[] CapabilityValue(NiCapability p) => p switch
    {
        NiCapability.MeasurementTypes => [10322, 10356], NiCapability.SampleModes => [10123],
        NiCapability.VoltageRanges => [-5, 5], NiCapability.Couplings => [3], NiCapability.MinimumRate => [51200d / 31],
        NiCapability.MaximumSingleRate or NiCapability.MaximumMultiRate => [51200], NiCapability.Simultaneous => [1],
        NiCapability.ExcitationCurrents => [.002], _ => throw new ArgumentOutOfRangeException(nameof(p))
    };
    [Theory] [InlineData("NI 9234")] [InlineData("Another synchronous NI device")]
    public void QueriedCapabilitiesEnableCompatibleDevicesWithoutProductAllowlist(string product)
    {
        var cap = NiDeviceCapabilities.Read(product, 4, CapabilityValue);
        Assert.True(cap.Supported); Assert.Equal(5, cap.InputRangeVolts); Assert.Equal(.002, cap.IepeCurrentAmps);
        Assert.Equal(new[] { InputCoupling.DC, InputCoupling.AC }, cap.Couplings);
        Assert.Equal(51200d / 31, cap.MinimumRateHz); Assert.Equal(51200, cap.MaximumRateHz);
        Assert.False(cap.SupportsIepeDiagnostics); Assert.True(cap.SettleAfterStart);
        cap.Validate(new("cDAQ1Mod1", [new("cDAQ1Mod1/ai3", InputCoupling.AC, 5, .002)], 4096, 256));
    }
    [Fact]
    public void Usb4431RetainsItsDiagnosticAndSettlingPathButUsesQueriedValues()
    {
        var cap = NiDeviceCapabilities.Read("USB-4431", 4, p => p switch
        { NiCapability.VoltageRanges => [-10, 10], NiCapability.ExcitationCurrents => [.0021], _ => CapabilityValue(p) });
        Assert.True(cap.Supported); Assert.True(cap.SupportsIepeDiagnostics); Assert.False(cap.SettleAfterStart);
        Assert.Equal(10, cap.InputRangeVolts); Assert.Equal(.0021, cap.IepeCurrentAmps);
    }
    [Fact]
    public void QueryFailureIsDistinctFromVoltageOnlyAndNeverGuessesPowerCapabilities()
    {
        var failed = NiDeviceCapabilities.Read("NI 9234", 4, p => p == NiCapability.ExcitationCurrents ? throw new IOException("injected current query failure") : CapabilityValue(p));
        Assert.False(failed.Supported); Assert.Empty(failed.IepeCurrents); Assert.Contains("查询失败", failed.IepeAvailability);
        var unpowered = NiDeviceCapabilities.Read("Voltage only", 4, p => p switch
        { NiCapability.MeasurementTypes => [10322], NiCapability.ExcitationCurrents => throw new Exception("Must not query excitation"), _ => CapabilityValue(p) });
        Assert.True(unpowered.Supported); Assert.Empty(unpowered.IepeCurrents); Assert.Contains("未报告", unpowered.IepeAvailability);
    }
    [Theory] [InlineData("range")] [InlineData("coupling")] [InlineData("rate")] [InlineData("measurement")] [InlineData("continuous")] [InlineData("synchronous")] [InlineData("query")]
    public void IncompatibleOrUnknownCapabilitiesRemainUnavailable(string defect)
    {
        var cap = NiDeviceCapabilities.Read("NI 9234", 4, p => (defect, p) switch
        {
            ("range", NiCapability.VoltageRanges) => [-5, 5, 10], ("coupling", NiCapability.Couplings) => [0],
            ("rate", NiCapability.MaximumMultiRate) => [double.NaN], ("measurement", NiCapability.MeasurementTypes) => [10356],
            ("continuous", NiCapability.SampleModes) => [], ("synchronous", NiCapability.Simultaneous) => [0],
            ("query", NiCapability.VoltageRanges) => throw new NiDaqmxException("range", -123, "injected"), _ => CapabilityValue(p)
        });
        Assert.False(cap.Supported); Assert.NotEmpty(cap.Description); Assert.False(cap.SupportsIepeDiagnostics);
    }
    [Fact]
    public void MultipleCurrentValuesAndFixedCouplingAreValidatedExactly()
    {
        var cap = NiDeviceCapabilities.Read("Variable IEPE", 4, p => p switch
        { NiCapability.ExcitationCurrents => [0, .004, .002, .004], NiCapability.Couplings => [1], _ => CapabilityValue(p) });
        Assert.Equal(new[] { .002, .004 }, cap.IepeCurrents);
        cap.Validate(new("Dev1", [new("Dev1/ai0", InputCoupling.AC, 5, .004)], 4096, 256));
        Assert.Throws<NotSupportedException>(() => cap.Validate(new("Dev1", [new("Dev1/ai0", InputCoupling.DC, 5)], 4096, 256)));
        Assert.Throws<NotSupportedException>(() => cap.Validate(new("Dev1", [new("Dev1/ai0", InputCoupling.AC, 5, .0021)], 4096, 256)));
        Assert.Throws<NotSupportedException>(() => cap.Validate(new("Dev1", [new("Dev1/ai0", InputCoupling.AC, 10)], 4096, 256)));
    }
    [Fact]
    public async Task ModuleCaptureUsesActualRateDiscardsSettlingAndDoesNotCallUnsupportedDiagnostics()
    {
        var cap = NiDeviceCapabilities.Read("NI 9234", 4, CapabilityValue);
        var device = new VoltageDevice("cDAQ1Mod1", "NI 9234", "FIXTURE", false, Enumerable.Range(0, 4).Select(i => $"cDAQ1Mod1/ai{i}"), cap);
        var api = new Api { Devices = [device], Rate = 51200d / 12 };
        var settings = new VoltageCaptureSettings(device.Name, [new("cDAQ1Mod1/ai2", InputCoupling.AC, 5, .002), new("cDAQ1Mod1/ai0", InputCoupling.AC, 5, .002)], 4096, 256);
        using (var stream = new NiDaqmxDeviceProvider(api, TimeSpan.FromSeconds(1), TimeSpan.FromMilliseconds(10)).Open(settings))
        {
            Assert.Equal(51200d / 12, stream.Info.ActualRateHz);
            await foreach (var block in stream.ReadAsync())
            {
                Assert.Equal(0, block.StartSample); Assert.Equal(43 * .003, block.Value(0, 0));
                Assert.Equal(43 * .001, block.Value(0, 1));
                Assert.All(stream.IepeDiagnostics!.Channels, c => Assert.Equal(IepeLineState.NotSupported, c.State));
                Assert.False(stream.IepeDiagnostics.RequiresStop); Assert.Null(stream.IepeDiagnostics.CheckedUtc); break;
            }
        }
        Assert.DoesNotContain("iepe-check", api.Calls); Assert.Single(api.Calls, c => c == "start");
        Assert.Equal(2, api.DisabledInputs.Count); Assert.Single(api.Calls, c => c == "clear");
    }
    [Fact]
    public async Task CancellationDuringModuleSettlingStillStopsAndDisablesExcitation()
    {
        var cap = NiDeviceCapabilities.Read("NI 9234", 4, CapabilityValue);
        var api = new Api { Devices = [new("Dev1", "NI 9234", "FIXTURE", false, ["Dev1/ai0", "Dev1/ai1"], cap)] };
        using var cancel = new CancellationTokenSource(); api.Before = s => { if (s == "read") cancel.Cancel(); };
        using var stream = new NiDaqmxDeviceProvider(api, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(5))
            .Open(new("Dev1", [new("Dev1/ai0", InputCoupling.AC, 5, .002)], 4096, 256));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => { await foreach (var block in stream.ReadAsync(cancel.Token)) Assert.Fail("Settling samples must not escape"); });
        Assert.Single(api.DisabledInputs); Assert.Contains("stop", api.Calls); Assert.Single(api.Calls, c => c == "clear");
    }
}
