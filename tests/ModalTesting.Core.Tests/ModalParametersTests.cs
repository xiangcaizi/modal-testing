using ModalTesting.Core.Models;
using ModalTesting.Core.Units;

namespace ModalTesting.Core.Tests;

public class ModalParametersTests
{
    [Fact]
    public void ConvertsSignedParametersAndPositionsWhileKeepingRawCopies()
    {
        double[] shape = [-2, 3];
        double[] positions = [0, 2];
        var mode = new ModalMode(100, 0.025, -2, -4, shape);
        var data = new ModalParameters([mode], positions, CmpUnitSystem.Imperial, UnitOrigin.FileHeader, "reference.cmp");
        shape[0] = 100;
        positions[1] = 100;
        Assert.Equal(-0.90718474, data.Modes[0].Mass!.Value, 10);
        Assert.InRange(data.Modes[0].Stiffness!.Value, -700.507341, -700.507340);
        Assert.Equal(0.0508, data.LocationsMetres[1], 12);
        Assert.Equal(2, data.OriginalLocations[1]);
        Assert.Equal(-2, data.OriginalModes[0].Mass);
        Assert.Equal(-2, data.Modes[0].Shape[0]);
        Assert.Equal(2.5, data.Modes[0].DampingPercent);
        Assert.Equal(100, data.Modes[0].FrequencyHz);
        Assert.Throws<NotSupportedException>(() => ((IList<double>)data.Modes[0].Shape)[0] = 1);
    }

    [Fact]
    public void MissingMassAndStiffnessRemainMissingAndMetricLocationsUseMillimetres()
    {
        var data = new ModalParameters([new ModalMode(100, 0, null, null, [1, -1])], [0, 20],
            CmpUnitSystem.Metric, UnitOrigin.UserSelection, "legacy.cmp");
        Assert.Null(data.Modes[0].Mass);
        Assert.Null(data.Modes[0].Stiffness);
        Assert.Equal(0.02, data.LocationsMetres[1]);
        Assert.Equal(UnitOrigin.UserSelection, data.UnitOrigin);
    }

    [Theory]
    [InlineData(0, 0.02)]
    [InlineData(double.PositiveInfinity, 0.02)]
    [InlineData(100, -0.01)]
    [InlineData(100, 1)]
    [InlineData(100, double.NaN)]
    public void RejectsUnsupportedFrequencyAndDamping(double frequency, double damping) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new ModalMode(frequency, damping, null, null, [1]));

    [Fact]
    public void RejectsPartialOrNonfiniteParametersAndShapeSizeMismatch()
    {
        Assert.Throws<ArgumentException>(() => new ModalMode(100, 0.02, 1, null, [1]));
        Assert.Throws<ArgumentException>(() => new ModalMode(100, 0.02, 1, double.NaN, [1]));
        Assert.Throws<ArgumentException>(() => new ModalMode(100, 0.02, null, null, [double.NaN]));
        Assert.Throws<ArgumentException>(() => new ModalParameters([new ModalMode(100, 0.02, null, null, [1])],
            [0, 1], CmpUnitSystem.Metric, UnitOrigin.FileHeader, "bad"));
    }

    [Fact]
    public void RejectsSiConversionOverflowAndUnderflow()
    {
        Assert.Throws<ArgumentException>(() => new ModalParameters([new ModalMode(100, 0.02, 1, double.MaxValue, [1])],
            [0], CmpUnitSystem.Imperial, UnitOrigin.FileHeader, "bad"));
        Assert.Throws<ArgumentException>(() => new ModalParameters([new ModalMode(100, 0.02, null, null, [1])],
            [double.Epsilon], CmpUnitSystem.Metric, UnitOrigin.FileHeader, "bad"));
    }
}
