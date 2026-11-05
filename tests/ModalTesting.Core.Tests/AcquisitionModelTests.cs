using ModalTesting.Core.Acquisition;

namespace ModalTesting.Core.Tests;

public sealed class AcquisitionModelTests
{
    private static ImpactRecord Record(VoltageSample[]? values = null)
    {
        var settings = new AcquisitionSettings(1024, 256, 4, 20, AcquisitionSettings.Default.Force, AcquisitionSettings.Default.Response);
        values ??= new VoltageSample[256]; values[4] = new(.3, .4);
        return new(Guid.NewGuid(), DateTimeOffset.UtcNow, CaptureOrigin.Simulation, "fixture", settings, 0, values);
    }

    [Theory]
    [InlineData(0, 256, 4, 20)] [InlineData(51201, 256, 4, 20)] [InlineData(1024, 255, 4, 20)]
    [InlineData(1024, 32769, 4, 20)] [InlineData(1024, 256, 0, 20)] [InlineData(1024, 256, 129, 20)]
    [InlineData(1024, 256, 4, 0)] [InlineData(1024, 256, 4, 1000)] [InlineData(1024, 256, 4, double.NaN)]
    public void InvalidConfigurationsAreRejected(int rate, int count, int pre, double threshold)
    {
        Assert.Throws<ArgumentException>(() => new AcquisitionSettings(rate, count, pre, threshold,
            AcquisitionSettings.Default.Force, AcquisitionSettings.Default.Response));
    }

    [Fact]
    public void CalibrationAndSampleBlocksRejectInvalidValues()
    {
        Assert.Throws<ArgumentException>(() => new ChannelSettings("F", "1", "+Z", SignalQuantity.Force, 0, 10));
        Assert.Throws<ArgumentException>(() => new ChannelSettings("F", "1", "+Z", SignalQuantity.Force, double.PositiveInfinity, 10));
        Assert.Throws<ArgumentException>(() => new SampleBlock(0, new[] { new VoltageSample(double.NaN, 0) }));
        Assert.Throws<ArgumentException>(() => new SampleBlock(0, Array.Empty<VoltageSample>()));
        Assert.Throws<ArgumentException>(() => new SampleBlock(long.MaxValue, new[] { new VoltageSample(0, 0) }));
    }

    [Fact]
    public void RawSamplesAreDefensivelyCopiedAndReviewDoesNotMutateThem()
    {
        var values = new VoltageSample[256]; var record = Record(values); values[4] = new(9, 9);
        Assert.Equal(.3, record.Samples[4].ForceVolts); Assert.Equal(30, record.ForcePeakNewtons);
        var accepted = new ImpactEntry(record, ImpactDecision.Accepted, "");
        var rejected = new ImpactEntry(record, ImpactDecision.Rejected, "重复敲击");
        Assert.Same(accepted.Record, rejected.Record);
        Assert.Throws<ArgumentException>(() => new ImpactEntry(record, ImpactDecision.Rejected, " "));
        Assert.Throws<ArgumentException>(() => new ImpactEntry(record, ImpactDecision.Accepted, "旧拒绝原因"));
    }

    [Fact]
    public void IncompleteInvalidTriggerAndOverrangeRecordsAreRejected()
    {
        var valid = Record();
        void Create(IEnumerable<VoltageSample> values) => new ImpactRecord(valid.Id, valid.CapturedUtc, valid.Origin,
            valid.Source, valid.Settings, 0, values);
        Assert.Throws<ArgumentException>(() => Create(valid.Samples.Take(255)));
        Assert.Throws<ArgumentException>(() => Create(new VoltageSample[256]));
        var over = valid.Samples.ToArray(); over[8] = new(11, 0);
        Assert.Throws<ArgumentException>(() => Create(over));
        var invalid = valid.Samples.ToArray(); invalid[8] = new(0, double.NaN);
        Assert.Throws<ArgumentException>(() => Create(invalid));
    }

    [Fact]
    public void SessionLimitsAndDuplicateIdsAreEnforced()
    {
        var record = Record(); var entry = new ImpactEntry(record, ImpactDecision.Pending, "");
        Assert.Throws<ArgumentException>(() => new AcquisitionSession(record.Settings, new[] { entry, entry }));
        Assert.Throws<ArgumentException>(() => new AcquisitionSession(record.Settings, Enumerable.Repeat(entry, 101)));
        var many = Enumerable.Range(0, 100).Select(_ => new ImpactEntry(Record(), ImpactDecision.Pending, "")).ToArray();
        Assert.Equal(100, new AcquisitionSession(record.Settings, many).Entries.Count);
    }
}
