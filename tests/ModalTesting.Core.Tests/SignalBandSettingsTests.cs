using ModalTesting.Core.Signals;

namespace ModalTesting.Core.Tests;
public sealed class SignalBandSettingsTests
{
    [Fact]
    public void ReferenceMustBeAMemberOfTheCheckedRegionsAndBandCannotExceedNyquist()
    {
        var r = new SignalRegion(Guid.NewGuid(), "A", "", new(0, 0, 4096, 1024, 50, SignalWindow.Hann, true, SignalCalibrationSet.Voltage), true);
        var group = new SignalRegionGroup(r.Id, [r], new(100, 300, r.Id)); group.Validate(4096, 4096);
        Assert.Throws<FormatException>(() => (group with { Band = group.Band! with { ReferenceId = Guid.NewGuid() } }).Validate(4096, 4096));
        Assert.Throws<FormatException>(() => (group with { Regions = [r with { Compare = false }] }).Validate(4096, 4096));
        Assert.Throws<ArgumentException>(() => (group with { Band = new(0, 3000) }).Validate(4096, 4096));
        (group with { Band = group.Band! with { ReferenceId = null } }).Validate(4096, 4096);
    }
}
