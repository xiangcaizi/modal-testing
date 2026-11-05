using System.Numerics;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Models;

namespace ModalTesting.Core.Tests;

public sealed class SpectralModelTests
{
    private static ImpactRecord Record(string point = "R1", bool overload = false)
    {
        var settings = new AcquisitionSettings(1024, 256, 16, 20, AcquisitionSettings.Default.Force,
            new("A", point, "+Z", SignalQuantity.Acceleration, .01, 10));
        var samples = new VoltageSample[256]; samples[16] = new(overload ? 10 : .4, .8);
        return new(Guid.NewGuid(), DateTimeOffset.UtcNow, CaptureOrigin.Simulation, "fixture", settings, 0, samples);
    }
    private static AcquisitionSession Session(params ImpactRecord[] records) => new(AcquisitionSettings.Default,
        records.Select(r => new ImpactEntry(r, ImpactDecision.Accepted, "")));
    private static SpectralDensity[] Densities() => Enumerable.Repeat(new SpectralDensity(1, 4, new Complex(2, 0)), 129).ToArray();

    [Fact]
    public void ResultIsImmutableAndCannotBeAttachedToChangedInputsOrOptions()
    {
        var input = Record(); var session = Session(input); var densities = Densities();
        var result = new SpectralAnalysis(session, new(), densities); densities[0] = default;
        Assert.Equal(1, result.Bins[0].Density.Force); Assert.Equal(input.Id, Assert.Single(result.RecordIds));
        Assert.Null(result.Bins[0].Coherence); Assert.Equal(2, result.Bins[0].Magnitude);
        _ = new ModalProject(null, null, null, null, null, session, new(), result);
        Assert.Throws<ArgumentException>(() => new ModalProject(null, null, null, null, null, Session(Record()), new(), result));
        Assert.Throws<ArgumentException>(() => new ModalProject(null, null, null, null, null, session, new(SpectralWindow.PeriodicHann), result));
    }

    [Theory]
    [InlineData("negative")] [InlineData("infinite")] [InlineData("cross")] [InlineData("nan")]
    [InlineData("length")] [InlineData("no-input")] [InlineData("overload")] [InlineData("different-point")]
    public void InvalidOrIncompatibleSpectraAreRejected(string defect)
    {
        var session = Session(Record()); var values = Densities();
        switch (defect)
        {
            case "negative": values[0] = new(-1, 4, 0); break;
            case "infinite": values[0] = new(double.PositiveInfinity, 4, 0); break;
            case "cross": values[0] = new(1, 1, 2); break;
            case "nan": values[0] = new(1, 4, new Complex(double.NaN, 0)); break;
            case "length": values = values[..^1]; break;
            case "no-input": session = Session(); break;
            case "overload": session = Session(Record(overload: true)); break;
            case "different-point": session = Session(Record(), Record("R2")); break;
        }
        Assert.Throws<ArgumentException>(() => new SpectralAnalysis(session, new(), values));
    }

    [Fact]
    public void InvalidWindowIsRejected() => Assert.Throws<ArgumentException>(() => new SpectralOptions((SpectralWindow)99));
}
