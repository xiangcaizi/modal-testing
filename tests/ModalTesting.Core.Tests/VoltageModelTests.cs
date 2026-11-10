using ModalTesting.Core.Acquisition;

namespace ModalTesting.Core.Tests;

public sealed class VoltageModelTests
{
    [Theory]
    [InlineData(0)] [InlineData(999)] [InlineData(102401)] [InlineData(double.NaN)] [InlineData(double.PositiveInfinity)]
    public void InvalidRequestedOrActualRatesAreRejected(double rate)
    {
        var a = new VoltageInput("Dev1/ai0", InputCoupling.DC); var b = new VoltageInput("Dev1/ai1", InputCoupling.AC);
        Assert.Throws<ArgumentException>(() => new VoltageCaptureSettings("Dev1", a, b, rate, 256));
        var device = new VoltageDevice("Dev1", "USB-4431", "FIXTURE", false, new[] { a.PhysicalChannel, b.PhysicalChannel });
        Assert.Throws<ArgumentException>(() => new VoltageStreamInfo(device, new("Dev1", a, b, 4096, 256), rate));
    }
    [Fact]
    public void ChannelSafetyAndRecordImmutabilityAreEnforcedWithoutInventedCalibration()
    {
        Assert.Throws<ArgumentException>(() => new VoltageInput("Dev1/ai0", InputCoupling.DC, excitationAmps: .0021));
        Assert.Throws<ArgumentException>(() => new VoltageInput("Dev1/ai0", InputCoupling.DC, rangeVolts: 0));
        var a = new VoltageInput("Dev1/ai0", InputCoupling.DC); var b = new VoltageInput("Dev1/ai1", InputCoupling.AC);
        Assert.Throws<ArgumentException>(() => new VoltageCaptureSettings("Dev1", a, a, 4096, 256));
        Assert.Throws<ArgumentException>(() => new VoltageCaptureSettings("Dev2", a, b, 4096, 256));
        var inputs = new[] { a.PhysicalChannel, b.PhysicalChannel };
        var device = new VoltageDevice("Dev1", "USB-4431", "FIXTURE", false, inputs); inputs[0] = "changed";
        var info = new VoltageStreamInfo(device, new("Dev1", a, b, 4096, 256), 4096.25);
        var samples = new RawVoltageSample[256]; samples[0] = new(10.01, -3);
        var record = new VoltageRecord(Guid.NewGuid(), DateTimeOffset.UtcNow, info, samples); samples[0] = default;
        Assert.Equal(new RawVoltageSample(10.01, -3), record.Samples[0]); Assert.True(record.HasOverload);
        Assert.Equal(255 / 4096.25, record.TimeSeconds(255));
        Assert.Throws<ArgumentOutOfRangeException>(() => record.TimeSeconds(256));
        Assert.Throws<ArgumentException>(() => new VoltageRecord(Guid.NewGuid(), DateTimeOffset.UtcNow, info, samples.Take(255)));
        samples[1] = new(double.NaN, 0);
        Assert.Throws<ArgumentException>(() => new VoltageRecord(Guid.NewGuid(), DateTimeOffset.UtcNow, info, samples));
    }

    [Fact]
    public void RangeIsValidatedByDeviceCapabilitiesRatherThanAUniversalTenVoltConstraint()
    {
        var input = new VoltageInput("Other/ai0", InputCoupling.DC, 5);
        var settings = new VoltageCaptureSettings("Other", [input], 4096, 256);
        var fiveVolt = new VoltageDeviceCapabilities(true, 1, 1000, 102400, null, "Test five volt input", InputRangeVolts: 5);
        fiveVolt.Validate(settings);
        Assert.Throws<NotSupportedException>(() => VoltageDeviceCapabilities.LegacyPair.Validate(settings));
        Assert.Throws<ArgumentException>(() => new VoltageInput("Other/ai0", InputCoupling.DC, double.NaN));
        Assert.Throws<ArgumentException>(() => new VoltageInput("Other/ai0", InputCoupling.DC, double.PositiveInfinity));
    }
}
