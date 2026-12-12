using System.Numerics;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Models;

namespace ModalTesting.TestSupport;

internal static class AnalyticSpectrum
{
    public static MultiModeFitResult GappedMultiFit(bool highCluster = false)
    {
        double start = highCluster ? 999 : 10;
        double[] seeds = [start + .3, start + .7];
        // Independent dimensional oscillators on a valid, highly nonuniform input grid.
        var frequencies = Enumerable.Range(0, 101).Select(i => start + i * .01)
            .Concat(highCluster ? [.5d] : [2000d]).Order();
        var input = new FrequencyResponse(frequencies.Select(f =>
        {
            var w = 2 * Math.PI * f;
            var h = seeds.Select(fn => 1 / new Complex(Math.Pow(2 * Math.PI * fn, 2) - w * w,
                2 * .00015 * 2 * Math.PI * fn * w)).Aggregate(Complex.Zero, (a, b) => a + b);
            return new FrfSample(f, h);
        }), ModalTesting.Core.Units.FrfUnit.MetresPerNewton, UnitOrigin.Derived, "independent-gapped-grid");
        var search = new LocalModalSearchSettings([
            new("1", start, start + .5, .00001, .1),
            new("2", start + .5, start + 1, .00001, .1)]);
        return new(input, highCluster ? 1 : 10, 1000, seeds,
            seeds.Select(fn => new FittedMode(fn, .00015, 1 / Math.Pow(2 * Math.PI * fn, 2))), Complex.Zero, search);
    }

    // Independent dimensional equation: H_aF = -w² / (k - m*w² + i*c*w).
    // The impulse record supplies valid provenance only; these densities are analytic, not its FFT.
    public static SpectralAnalysis Create(double frequency = 120, double damping = .02, double sign = 1, int? gap = null)
        => CreateProject(frequency, damping, sign, gap).Spectra!;

    public static ModalProject CreateProject(double frequency = 120, double damping = .02, double sign = 1, int? gap = null, bool secondMode = false)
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
            if (secondMode) h += -w * w / new Complex(2.5 * (Math.Pow(2 * Math.PI * 160, 2) - w * w), 2 * .015 * 2.5 * 2 * Math.PI * 160 * w);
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

    public static ModalProject MultiProject(bool spectral)
    {
        var project = CreateProject(secondMode: true); var derived = new SpectralFitInput(project.Spectra!, 100, 180);
        var input = spectral ? derived.Response : new FrequencyResponse(derived.Response.Samples,
            ModalTesting.Core.Units.FrfUnit.MetresPerNewton, UnitOrigin.FileHeader, "independent-two-mode-fixture");
        var fit = new MultiModeFitResult(input, 100, 180, [120, 160],
            [new(120, .02, 1 / (2 * Math.Pow(2 * Math.PI * 120, 2))), new(160, .015, 1 / (2.5 * Math.Pow(2 * Math.PI * 160, 2)))], Complex.Zero);
        return new(spectral ? null : input, null, null, spectral ? null : new(100, 180, CurveKind.Magnitude), null,
            spectral ? project.Acquisition : null, spectral ? project.SpectralOptions : null, spectral ? project.Spectra : null,
            multiMode: new(fit, spectral ? derived : null));
    }

    public static JointFitAssessment Assessment(MultiModeFitResult baseline, bool failed = false) => new(baseline, true,
        Enum.GetValues<JointTrialKind>().Select(kind =>
        {
            var settings = JointFitAssessment.Settings(baseline, kind);
            return failed && kind == JointTrialKind.TrimLow ? new JointFitTrial(kind, null, "频段不足") :
                new JointFitTrial(kind, new(baseline.Input, settings.Low, settings.High, settings.Seeds, baseline.Modes, baseline.Background), null);
        }));

    public static ModalProject AssessedProject(bool spectral, bool failed = false)
    {
        var p = MultiProject(spectral); var m = p.MultiMode!;
        return new(p.Frf, p.Cmp, p.Fit, p.View, p.SelectedModeNumber, p.Acquisition, p.SpectralOptions, p.Spectra,
            multiMode: new(m.Fit, m.SpectralInput, Assessment(m.Fit, failed)));
    }
}
