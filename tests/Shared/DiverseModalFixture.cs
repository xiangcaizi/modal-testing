using System.Numerics;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Models;
using ModalTesting.Core.Signals;

namespace ModalTesting.TestSupport;
public sealed record DiverseModalCase(string Name, double[] Frequencies, double[] Damping, double[] Gains, bool Holdout = false, bool Interference = false)
{
    public EvaluationPole[] TruthModes => Frequencies.Select((f, i) => new EvaluationPole(f, Damping[i])).ToArray();
    public Complex Response(int channel, double f)
    {
        var value = new Complex(1e-9, 0);
        for (var i = 0; i < Frequencies.Length; i++) value += 1e-7 * Gains[i] / new Complex(1 - Math.Pow(f / Frequencies[i], 2), 2 * Damping[i] * f / Frequencies[i]);
        if (Interference) value += 1e-7 / new Complex(1 - Math.Pow(f / 183, 2), 2 * .012 * f / 183);
        return value;
    }
    public SignalTransferInput Create(double noise, int seed)
    {
        const int averages = 64;
        var header = SignalTransferFixture.Header(); var options = SignalTransferFixture.Options(header, 2048L * averages) with { SegmentLength = 2048 };
        var random = new Random(seed);
        double Gaussian() => Math.Sqrt(-2 * Math.Log(1 - random.NextDouble())) * Math.Cos(2 * Math.PI * random.NextDouble());
        var spectrum = new SignalTransferSpectrum(new(header, new(options.SampleCount, header.StartedUtc.AddSeconds(options.SampleCount / header.ActualRateHz), SignalCompletion.Stopped, ""),
            options, 1, new string('D', 64), 0, 0), Enumerable.Range(0, 1025).Select(k =>
            {
                var f = .5 * k; var std = 1e-6 * noise;
                var measured = Response(1, f) + std / Math.Sqrt(2) * new Complex(Gaussian(), Gaussian());
                var omega2 = Math.Pow(2 * Math.PI * f, 2); var h = -omega2 * measured;
                return new SpectralDensity(1, h.Magnitude * h.Magnitude + averages * Math.Pow(omega2 * std, 2), h);
            }));
        return new(spectrum, 20, 400);
    }
    public static IReadOnlyList<DiverseModalCase> Cases { get; } = [
        new("isolated", [95], [.012], [1]),
        new("near-pair", [135, 141], [.016, .022], [1, -.65]),
        new("weak-third", [67, 169, 289], [.011, .018, .024], [1, -.7, .025]),
        new("five-modes", [48, 103, 177, 252, 338], [.012, .015, .02, .018, .025], [1, -.5, .8, -.3, .15]),
        new("broad-mode", [85, 225], [.07, .11], [1, .6]),
        new("band-edge", [23, 120, 396], [.025, .015, .018], [.5, 1, .5]),
        new("unresolved", [89, 170], [.002, .018], [1, .5]),
        new("noise-only", [], [], []),
        new("coherent-only", [], [], [], Interference: true),
        new("holdout-three-close", [112, 117, 127], [.012, .026, .016], [1, -.6, .4], true),
        new("holdout-four-weak", [57, 143, 218, 315], [.018, .012, .03, .015], [.6, -.03, 1, -.3], true),
        new("holdout-six", [43, 84, 156, 194, 278, 353], [.02, .01, .025, .016, .012, .025], [1, -.4, .7, -.6, .3, .2], true),
        new("holdout-broad-edge", [28, 181, 385], [.06, .09, .025], [.5, 1, -.5], true),
        new("holdout-noise", [], [], [], true),
        new("holdout-coherent", [], [], [], true, true)
    ];
}
