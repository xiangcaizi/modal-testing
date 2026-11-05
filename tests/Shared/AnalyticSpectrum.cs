using System.Numerics;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Models;

namespace ModalTesting.TestSupport;

internal static class AnalyticSpectrum
{
    // Independent dimensional equation: H_aF = -w² / (k - m*w² + i*c*w).
    // The impulse record supplies valid provenance only; these densities are analytic, not its FFT.
    public static SpectralAnalysis Create(double frequency = 120, double damping = .02, double sign = 1, int? gap = null)
        => CreateProject(frequency, damping, sign, gap).Spectra!;

    public static ModalProject CreateProject(double frequency = 120, double damping = .02, double sign = 1, int? gap = null)
    {
        var settings = AcquisitionSettings.Default;
        var raw = new VoltageSample[settings.SampleCount]; raw[settings.PreTriggerSamples] = new(.4, .4);
        var record = new ImpactRecord(Guid.NewGuid(), DateTimeOffset.UtcNow, CaptureOrigin.Simulation, "analytic-test-fixture", settings, 0, raw);
        var session = new AcquisitionSession(settings, new[] { new ImpactEntry(record, ImpactDecision.Accepted, "") });
        var mass = 2d; var wn = 2 * Math.PI * frequency;
        var stiffness = mass * wn * wn; var viscous = 2 * damping * mass * wn;
        var densities = Enumerable.Range(0, settings.SampleCount / 2 + 1).Select(i =>
        {
            var w = 2 * Math.PI * i * settings.SampleRateHz / settings.SampleCount;
            var h = -sign * w * w / new Complex(stiffness - mass * w * w, viscous * w);
            return i == gap ? new SpectralDensity(0, 0, Complex.Zero) : new SpectralDensity(1, h.Magnitude * h.Magnitude, h);
        });
        return new ModalProject(null, null, null, null, null, session, SpectralOptions.Default,
            new SpectralAnalysis(session, SpectralOptions.Default, densities));
    }

    public static SpectralModeFit ExactFit(SpectralAnalysis spectrum)
    {
        var input = new SpectralFitInput(spectrum, 100, 140);
        return new(input, new SingleModeFitResult(input.Response, 100, 140, 120, .02, 1 / (2 * Math.Pow(2 * Math.PI * 120, 2)),
            Complex.Zero, 0, 0, input.Response.Samples, Array.Empty<string>()));
    }
}
