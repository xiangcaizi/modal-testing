using ModalTesting.Core.Signals;

namespace ModalTesting.Core.Tests;

public sealed class SignalCalibrationTests
{
    [Theory]
    [InlineData(SignalSensorKind.Force, 100, SignalSensitivityUnit.MillivoltsPerNewton, SignalOutputUnit.Newton, 2)]
    [InlineData(SignalSensorKind.Force, .1, SignalSensitivityUnit.VoltsPerNewton, SignalOutputUnit.Newton, 2)]
    [InlineData(SignalSensorKind.Acceleration, 100, SignalSensitivityUnit.MillivoltsPerG, SignalOutputUnit.G, 2)]
    [InlineData(SignalSensorKind.Acceleration, 100, SignalSensitivityUnit.MillivoltsPerG, SignalOutputUnit.MetresPerSecondSquared, 19.6133)]
    [InlineData(SignalSensorKind.Acceleration, .1, SignalSensitivityUnit.VoltsPerG, SignalOutputUnit.G, 2)]
    [InlineData(SignalSensorKind.Acceleration, .1, SignalSensitivityUnit.VoltsPerG, SignalOutputUnit.MetresPerSecondSquared, 19.6133)]
    [InlineData(SignalSensorKind.Acceleration, 100, SignalSensitivityUnit.MillivoltsPerAcceleration, SignalOutputUnit.MetresPerSecondSquared, 2)]
    [InlineData(SignalSensorKind.Acceleration, .1, SignalSensitivityUnit.VoltsPerAcceleration, SignalOutputUnit.MetresPerSecondSquared, 2)]
    [InlineData(SignalSensorKind.Acceleration, 100, SignalSensitivityUnit.MillivoltsPerAcceleration, SignalOutputUnit.G, 2 / 9.80665)]
    [InlineData(SignalSensorKind.Acceleration, .1, SignalSensitivityUnit.VoltsPerAcceleration, SignalOutputUnit.G, 2 / 9.80665)]
    public void PointTwoVoltsConvertsUsingDeclaredSensitivityUnits(SignalSensorKind kind, double sensitivity, SignalSensitivityUnit input, SignalOutputUnit output, double expected)
    {
        var calibration = new SignalCalibration(kind, sensitivity, input, output);
        Assert.Equal(expected, .2 * calibration.ScalePerVolt(), 12);
        Assert.Equal(-expected, -.2 * calibration.ScalePerVolt(), 12);
    }

    [Theory]
    [InlineData(0)] [InlineData(-1)] [InlineData(double.NaN)] [InlineData(double.PositiveInfinity)]
    [InlineData(1e-300)] [InlineData(1e300)]
    public void InvalidOrUncomputableSensitivityIsRejected(double sensitivity) => Assert.Throws<ArgumentException>(() =>
        new SignalCalibration(SignalSensorKind.Acceleration, sensitivity, SignalSensitivityUnit.MillivoltsPerG, SignalOutputUnit.G).Validate());

    [Fact]
    public void MismatchedDimensionsAndNonIdentityVoltageCannotBeHiddenByLabels()
    {
        foreach (var c in new[]
        {
            new SignalCalibration(SignalSensorKind.Force, 10, SignalSensitivityUnit.MillivoltsPerG, SignalOutputUnit.Newton),
            new(SignalSensorKind.Acceleration, 10, SignalSensitivityUnit.MillivoltsPerG, SignalOutputUnit.Newton),
            new(SignalSensorKind.Voltage, 2, SignalSensitivityUnit.None, SignalOutputUnit.Volt),
            new((SignalSensorKind)99, 1, SignalSensitivityUnit.None, SignalOutputUnit.Volt)
        }) Assert.Throws<ArgumentException>(c.Validate);
        Assert.Throws<ArgumentException>(() => new SignalCalibrationSet(null!, SignalCalibration.Voltage).Validate());
        Assert.Equal(1, SignalCalibration.Voltage.ScalePerVolt());
    }
}
