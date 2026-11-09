using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Signals;

namespace ModalTesting.Core.Tests;

public sealed class MultichannelModelTests
{
    [Theory] [InlineData(1)] [InlineData(4)] [InlineData(16)] [InlineData(64)]
    public void InterleavedBlocksCopySamplesAndValidateFrameWidth(int channels)
    {
        var values = Enumerable.Range(0, channels * 3).Select(i => (double)i).ToArray();
        var block = new RawVoltageBlock(12, channels, values); values[0] = -99;
        Assert.Equal(3, block.SampleCount); Assert.Equal(0, block.Value(0, 0)); Assert.Equal(3 * channels - 1, block.Value(2, channels - 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => block.Value(0, channels));
        if (channels > 1) Assert.Throws<ArgumentException>(() => new RawVoltageBlock(0, channels, values.Skip(1)));
        Assert.Throws<InvalidOperationException>(() => block.Samples);
    }
    [Fact]
    public void CapabilityChecksAreIndependentOfModelNamesAndRespectAggregateRate()
    {
        var inputs = Enumerable.Range(0, 4).Select(i => new VoltageInput($"Dev/ai{i}", InputCoupling.DC)).ToArray();
        var settings = new VoltageCaptureSettings("Dev", inputs, 4096, 256);
        var capability = new VoltageDeviceCapabilities(true, 4, 1000, 50000, 20000, "fixture");
        var device = new VoltageDevice("Dev", "Another vendor model", "fixture", false, inputs.Select(i => i.PhysicalChannel), capability);
        Assert.Equal(4, new VoltageStreamInfo(device, settings, 4096).Settings.Inputs.Count);
        Assert.Throws<ArgumentException>(() => capability.Validate(new("Dev", inputs, 6000, 256)));
        Assert.Throws<ArgumentException>(() => (capability with { MaximumChannels = 2 }).Validate(settings));
        Assert.Throws<NotSupportedException>(() => VoltageDeviceCapabilities.Unsupported.Validate(settings));
        Assert.Throws<ArgumentException>(() => capability.Validate(settings, double.NaN));
    }
    [Fact]
    public void CalibrationCountsAndChannelBoundsMustAgreeWithTheRecord()
    {
        var set = SignalCalibrationSet.From(Enumerable.Repeat(SignalCalibration.Voltage, 4).ToArray());
        var options = new SignalAnalysisOptions(3, 0, 1024, 256, 50, SignalWindow.Hann, true, set);
        options.Validate(1024, 4);
        Assert.Throws<ArgumentException>(() => options.Validate(1024, 2));
        Assert.Throws<ArgumentException>(() => (options with { Channel = 4 }).Validate(1024, 4));
        Assert.Equal(set, SignalCalibrationSet.From(Enumerable.Repeat(SignalCalibration.Voltage, 4).ToArray()));
    }
}
