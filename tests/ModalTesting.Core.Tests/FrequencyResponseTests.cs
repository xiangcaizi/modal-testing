using System.Numerics;
using ModalTesting.Core.Models;
using ModalTesting.Core.Units;

namespace ModalTesting.Core.Tests;

public class FrequencyResponseTests
{
    [Fact]
    public void ConvertsBothComponentsToSiAndRetainsOriginalValues()
    {
        var input = new[] { new FrfSample(0, new Complex(3, -4)), new FrfSample(1, new Complex(5, 12)) };
        var response = new FrequencyResponse(input, FrfUnit.MicrometresPerNewton, UnitOrigin.UserSelection, "sample.frf");
        Assert.Equal(3e-6, response.Samples[0].Value.Real, 12);
        Assert.Equal(-4e-6, response.Samples[0].Value.Imaginary, 12);
        Assert.Equal(5e-6, response.Samples[0].Magnitude, 12);
        Assert.Equal(input[0], response.OriginalSamples[0]);
        input[0] = new FrfSample(100, Complex.Zero);
        Assert.Equal(0, response.OriginalSamples[0].FrequencyHz);
        Assert.Equal(UnitOrigin.UserSelection, response.UnitOrigin);
    }

    [Fact]
    public void ImperialUnitUsesPoundForceAndInternationalInch()
    {
        Assert.InRange(FrfUnit.InchesPerPoundForce.ScaleToSi, 0.00571014715, 0.00571014716);
        Assert.Equal(FrfQuantity.DisplacementPerForce, FrfUnit.InchesPerPoundForce.Quantity);
    }

    [Theory]
    [InlineData(1, 0, 0)]
    [InlineData(0, 1, 90)]
    [InlineData(-1, 0, 180)]
    [InlineData(0, -1, -90)]
    public void PhaseIsReportedInDegrees(double real, double imaginary, double expected)
    {
        Assert.Equal(expected, new FrfSample(10, new Complex(real, imaginary)).PhaseDegrees, 10);
    }

    [Fact]
    public void ZeroResponseHasUndefinedPhase() => Assert.True(double.IsNaN(new FrfSample(10, Complex.Zero).PhaseDegrees));

    [Theory]
    [InlineData(-1, 1)]
    [InlineData(1, 1)]
    [InlineData(2, 1)]
    [InlineData(double.NaN, 1)]
    [InlineData(0, double.PositiveInfinity)]
    public void RejectsInvalidFrequencyGrid(double first, double second)
    {
        Assert.Throws<ArgumentException>(() => new FrequencyResponse(
            [new(first, Complex.One), new(second, Complex.One)], FrfUnit.MetresPerNewton, UnitOrigin.FileHeader, "sample"));
    }

    [Fact]
    public void RejectsUnrepresentableResponsesAndConversionUnderflow()
    {
        foreach (var value in new[] { new Complex(double.NaN, 0), new Complex(double.PositiveInfinity, 0), new Complex(double.MaxValue, double.MaxValue) })
            Assert.Throws<ArgumentException>(() => new FrequencyResponse(
                [new(0, value), new(1, Complex.One)], FrfUnit.MetresPerNewton, UnitOrigin.FileHeader, "sample"));
        Assert.Throws<ArgumentException>(() => new FrequencyResponse(
            [new(0, new Complex(double.Epsilon, 0)), new(1, Complex.One)], FrfUnit.MicrometresPerNewton, UnitOrigin.FileHeader, "sample"));
    }

    [Fact]
    public void PreservesQuantityInsteadOfTreatingAccelerationAsDisplacement()
    {
        var response = new FrequencyResponse([new(1, Complex.One), new(2, Complex.One)],
            FrfUnit.AccelerationPerNewton, UnitOrigin.FileHeader, "sample");
        Assert.Equal(FrfQuantity.AccelerationPerForce, response.SourceUnit.Quantity);
        Assert.Equal("m/s²/N", response.SourceUnit.SiSymbol);
    }
}
