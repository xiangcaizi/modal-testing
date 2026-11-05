using System.Numerics;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Models;
using ModalTesting.Core.Units;

namespace ModalTesting.TestSupport;

internal static class SharedModalFixture
{
    public static readonly double[] Frequencies = [120, 175, 235, 290];
    public static readonly double[] Damping = [.02, .025, .018, .022];
    private static readonly double[][] Shapes = [[.35, .7, 1, .75, .4], [.8, 1, .2, -1, -.9], [1, .2, -.8, -.5, .3], [.1, -.5, 1, -.4, .8]];
    public static double Shape(int p, int m, bool nodes = false) => nodes && (p == 4 || p == 1 && m == 0) ? 0 : Shapes[m][p];
    public static double Coefficient(int p, int m, bool nodes = false) => (p == 2 ? -1 : 1) * Shape(p, m, nodes) * (1 - m * .15) / ((1.7 + m * .5) * Math.Pow(2 * Math.PI * Frequencies[m], 2));
    public static Measurement[] Create(int modes = 2, bool nodes = false, bool noisy = false, bool wrongPhase = false, bool spectral = false)
    {
        return Enumerable.Range(0, 5).Select(p =>
        {
            var definition = new MeasurementDefinition(Guid.NewGuid(), $"P{p + 1} 响应", new($"P{p + 1}", p == 2 ? MeasurementDirection.NegativeZ : MeasurementDirection.PositiveZ, (p + 1) / 5d, 0, 0),
                new("F1", MeasurementDirection.PositiveZ, 0, 0, 0));
            Complex Value(double f)
            {
                var w = 2 * Math.PI * f; var h = Complex.Zero;
                for (var m = 0; m < modes; m++)
                {
                    var mass = 1.7 + m * .5; var wn = 2 * Math.PI * Frequencies[m];
                    h += (p == 2 ? -1 : 1) * Shape(p, m, nodes) * (1 - m * .15) / new Complex(mass * (wn * wn - w * w), 2 * Damping[m] * mass * wn * w);
                }
                if (noisy) h += new Complex(Math.Sin(f * 2.73 + p), Math.Cos(f * 1.91 + p)) * 2e-8;
                return wrongPhase && p == 0 ? h * Complex.FromPolarCoordinates(1, .7) : h;
            }
            MeasurementData data;
            if (!spectral)
            {
                var high = modes == 2 ? 210 : 320;
                var frf = new FrequencyResponse(Enumerable.Range(0, (high - 90) * 4 + 1).Select(i => new FrfSample(90 + i * .25, Value(90 + i * .25))),
                    FrfUnit.MetresPerNewton, UnitOrigin.FileHeader, $"independent-modal-matrix-P{p + 1}");
                data = new(frf, view: new(90, high, CurveKind.Magnitude));
            }
            else
            {
                var s = AcquisitionSettings.Default;
                var settings = new AcquisitionSettings(s.SampleRateHz, s.SampleCount, s.PreTriggerSamples, s.TriggerNewtons,
                    new("力锤", "F1", "+Z", SignalQuantity.Force, .01, 10), new("响应", definition.Response.Code, p == 2 ? "-Z" : "+Z", SignalQuantity.Acceleration, .01, 10));
                var raw = new VoltageSample[settings.SampleCount]; raw[settings.PreTriggerSamples] = new(.4, .4);
                var record = new ImpactRecord(Guid.NewGuid(), DateTimeOffset.UtcNow, CaptureOrigin.Simulation, "analytic-provenance-only", settings, 0, raw);
                var session = new AcquisitionSession(settings, [new(record, ImpactDecision.Accepted, "")]);
                var densities = Enumerable.Range(0, settings.SampleCount / 2 + 1).Select(k =>
                {
                    var f = k * (double)settings.SampleRateHz / settings.SampleCount; var h = -Math.Pow(2 * Math.PI * f, 2) * Value(f);
                    return new SpectralDensity(1, h.Magnitude * h.Magnitude, h);
                });
                data = new(acquisition: session, spectra: new(session, SpectralOptions.Default, densities));
            }
            return new Measurement(definition, data);
        }).ToArray();
    }
    public static SharedModalInput Input(Measurement[]? items = null, int modes = 2, bool spectral = false) =>
        new(items ?? Create(modes, spectral: spectral), spectral ? MultiModeSource.ImpactSpectra : MultiModeSource.ImportedFrf, 95, modes == 2 ? 205 : 315, Frequencies.Take(modes), true);
    public static SharedModalResult Exact(Measurement[] items, bool spectral = false) => new(Input(items, spectral: spectral),
        [new(120, .02), new(175, .025)], Enumerable.Range(0, 5).Select(p => new[] { Coefficient(p, 0), Coefficient(p, 1) }), Enumerable.Repeat(Complex.Zero, 5));
}
