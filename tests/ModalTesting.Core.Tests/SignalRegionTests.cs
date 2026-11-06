using ModalTesting.Core.Signals;

namespace ModalTesting.Core.Tests;
public sealed class SignalRegionTests
{
    private static SignalAnalysisOptions Options => new(0, 0, 4096, 1024, 50, SignalWindow.Hann, true, SignalCalibrationSet.Voltage);
    private static SignalRegion Region(string name = "启动") => new(Guid.NewGuid(), name, "note", Options, true);
    [Fact]
    public void RangesCanOverlapButCollectionsMustRemainBoundedUniqueAndSingleChannel()
    {
        var first = Region(); var second = Region("稳定") with { Options = Options with { StartSample = 1024 } };
        new SignalRegionGroup(first.Id, [first, second]).Validate(8192);
        Assert.Throws<FormatException>(() => new SignalRegionGroup(null, [first, first]).Validate(8192));
        Assert.Throws<FormatException>(() => new SignalRegionGroup(null, [first, second with { Name = first.Name }]).Validate(8192));
        Assert.Throws<FormatException>(() => new SignalRegionGroup(Guid.NewGuid(), [first]).Validate(8192));
        Assert.Throws<FormatException>(() => new SignalRegionGroup(null, [first, second with { Options = second.Options with { Channel = 1 } }]).Validate(8192));
        Assert.Throws<FormatException>(() => new SignalRegionGroup(null, Enumerable.Range(0, 17).Select(i => Region(i.ToString())).ToArray()).Validate(8192));
    }
    [Theory]
    [InlineData("")] [InlineData(" ")] [InlineData(" a")] [InlineData("a\nb")]
    public void InvalidNamesAreRejected(string name) => Assert.Throws<FormatException>(() => Region(name).Validate(8192));
    [Fact]
    public void MissingCalibrationAndOutOfRangeIntervalsAreRejected()
    {
        Assert.Throws<FormatException>(() => (Region() with { Options = Options with { Calibrations = null } }).Validate(8192));
        Assert.Throws<ArgumentException>(() => (Region() with { Options = Options with { StartSample = 6000 } }).Validate(8192));
    }
    [Theory]
    [InlineData("channel")] [InlineData("length")] [InlineData("window")] [InlineData("overlap")] [InlineData("mean")] [InlineData("calibration")]
    public void ComparisonRejectsSettingsThatChangeTheNumericalMeaning(string setting)
    {
        var different = setting switch
        {
            "channel" => Options with { Channel = 1 }, "length" => Options with { SegmentLength = 2048 },
            "window" => Options with { Window = SignalWindow.Rectangular }, "overlap" => Options with { OverlapPercent = 0 },
            "mean" => Options with { RemoveMean = false },
            _ => Options with { Calibrations = new(new(SignalSensorKind.Force, 10, SignalSensitivityUnit.MillivoltsPerNewton, SignalOutputUnit.Newton), SignalCalibration.Voltage) }
        };
        Assert.False(SignalRegionComparison.SameSettings(Options, different));
        Assert.True(SignalRegionComparison.SameSettings(Options, Options with { StartSample = 1024, SampleCount = 6144 }));
    }
}
