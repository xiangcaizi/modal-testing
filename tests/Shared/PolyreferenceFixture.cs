using System.Numerics;
using ModalTesting.Core.Models;
using ModalTesting.Core.Units;

namespace ModalTesting.TestSupport;

/// <summary>Independent analytical second-order systems; does not call any identification or fitting implementation.</summary>
public static class PolyreferenceFixture
{
    public static readonly double[][] Shapes = [[1, .35], [.4, 1], [-.7, .6]];
    public static readonly double[][] Participation = [[1, .25], [.3, 1]];
    public static FrfMatrixInput Create(double secondHz = 180, double gain = 1, double noise = 0,
        bool collinear = false, bool discrete = false, double weak = 1, int count = 801,
        double[]? outputGains = null, double[]? referenceGains = null, bool complexModes = false)
    {
        var random = new Random(91517); var frequencies = new[] { 100d, secondHz }; var damping = new[] { .012, .012 };
        var items = new List<Measurement>();
        for (var output = 0; output < 3; output++) for (var reference = 0; reference < 2; reference++)
        {
            var values = new List<FrfSample>();
            for (var k = 0; k < count; k++)
            {
                var f = 20 + 280d * k / (count - 1); var s = new Complex(0, 2 * Math.PI * f); var value = Complex.Zero;
                for (var mode = 0; mode < 2; mode++)
                {
                    var w = 2 * Math.PI * frequencies[mode];
                    var l = collinear ? (reference + 1) * Participation[mode][0] : Participation[mode][reference];
                    var numerator = Shapes[output][mode] * l * .01 * (mode == 0 ? 1 : weak);
                    if (discrete)
                    {
                        // Exact real-coefficient z-domain oscillator, independently specified by its conjugate roots.
                        var dt = .45 / 300; var pole = new Complex(-damping[mode] * w, w * Math.Sqrt(1 - damping[mode] * damping[mode]));
                        var root = Complex.Exp(pole * dt); var z = Complex.Exp(s * dt);
                        value += numerator * dt * dt / ((z - root) * (z - Complex.Conjugate(root)));
                    }
                    else if (complexModes)
                    {
                        var pole = new Complex(-damping[mode] * w, w * Math.Sqrt(1 - damping[mode] * damping[mode]));
                        var residue = new Complex(Shapes[output][mode], .2 * (output - mode)) * ComplexParticipation(mode)[reference] * .00001;
                        value += residue / (s - pole) + Complex.Conjugate(residue) / (s - Complex.Conjugate(pole));
                    }
                    else value += numerator / (s * s + 2 * damping[mode] * w * s + w * w);
                }
                value += noise * 1e-7 * new Complex(random.NextDouble() - .5, random.NextDouble() - .5);
                values.Add(new(f, value * gain * (outputGains?[output] ?? 1) * (referenceGains?[reference] ?? 1)));
            }
            var cell = 2 * output + reference;
            var definition = new MeasurementDefinition(Guid.Parse($"40000000-0000-0000-0000-{cell + 1:D12}"), $"H{output + 1}{reference + 1}",
                new($"R{output + 1}", MeasurementDirection.PositiveZ), new($"F{reference + 1}", MeasurementDirection.PositiveZ));
            items.Add(new(definition, new(new FrequencyResponse(values, FrfUnit.MetresPerNewton, UnitOrigin.Derived, "Independent oscillators"), view: new(20, 300, CurveKind.Magnitude))));
        }
        return new(items, 20, 300, true);
    }
    public static Complex[] ComplexParticipation(int mode) => mode == 0 ? [new(1, .2), new(.25, -.4)] : [new(.3, .5), new(1, -.15)];

    public static FrfMatrixInput ThreeReferences(double middleSpacing = 3, double noise = 0, double weak = 1, int seed = 91517)
    {
        var random = new Random(seed);
        double[] frequencies = [65, 110, 110 + middleSpacing, 240]; double[] dampings = [.008, .02, middleSpacing < .01 ? .02 : .025, .015];
        double[][] shapes = [[1, .3, -.2, .7], [.2, 1, .4, -.3], [-.5, .2, 1, .4], [.6, -.4, .3, 1]];
        double[][] participation = [[1, .2, .4], [.4, 1, -.3], [-.2, .5, 1], [.8, -.4, .6]];
        var items = Enumerable.Range(0, 12).Select(cell =>
        {
            var samples = Enumerable.Range(0, 1001).Select(k =>
            {
                var f = 20 + .28 * k; var s = new Complex(0, 2 * Math.PI * f); var value = Complex.Zero;
                for (var mode = 0; mode < 4; mode++)
                {
                    var w = 2 * Math.PI * frequencies[mode];
                    value += .01 * (mode == 2 ? weak : 1) * shapes[cell / 3][mode] * participation[mode][cell % 3] / (s * s + 2 * dampings[mode] * w * s + w * w);
                }
                value += noise * 1e-7 * new Complex(random.NextDouble() - .5, random.NextDouble() - .5);
                return new FrfSample(f, value);
            });
            return new Measurement(new(Guid.Parse($"50000000-0000-0000-0000-{cell + 1:D12}"), "Three refs " + cell,
                new("R" + cell / 3, MeasurementDirection.PositiveZ), new("F" + cell % 3, MeasurementDirection.PositiveZ)),
                new(new FrequencyResponse(samples, FrfUnit.MetresPerNewton, UnitOrigin.Derived, "Four independent oscillators"), view: new(20, 300, CurveKind.Magnitude)));
        });
        return new(items, 20, 300, true);
    }
}
