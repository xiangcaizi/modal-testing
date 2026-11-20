using System.Numerics;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Signals;

namespace ModalTesting.TestSupport;

/// <summary>Frozen prior to weighted scans. New validation structures, seeds and noise profiles are not tuning data.</summary>
public sealed record WeightedScanCase(DiverseModalCase Structure, string NoiseShape)
{
    public double NoiseMultiplier(double f) => NoiseShape switch
    {
        "step-mid" => f is >= 100 and <= 190 ? 15 : 1,
        "rising" => 1 + 12 * Math.Pow(f / 400, 2),
        "low-band" => f < 95 ? 18 : 1,
        "two-bands" => f is >= 135 and <= 165 or >= 270 and <= 300 ? 12 : 1,
        "held-smooth" => 1 + 16 * Math.Exp(-Math.Pow((f - 205) / 38, 2)),
        "held-falling" => 1 + 14 / (1 + Math.Pow(f / 100, 4)),
        "held-upper" => f > 245 ? 10 : 1,
        _ => throw new ArgumentException("Unknown frozen noise profile.")
    };
    public SignalTransferInput Covariance(double noise, int seed)
    {
        const int n = 2048, averages = 64;
        var header = SignalTransferFixture.Header();
        var options = SignalTransferFixture.Options(header, n * averages) with { SegmentLength = n };
        var random = new Random(seed);
        double Gaussian() => Math.Sqrt(-2 * Math.Log(1 - random.NextDouble())) * Math.Cos(2 * Math.PI * random.NextDouble());
        var spectrum = new SignalTransferSpectrum(new(header, new(options.SampleCount, header.StartedUtc.AddSeconds(options.SampleCount / header.ActualRateHz), SignalCompletion.Stopped, ""),
            options, 1, new string('E', 64), 0, 0), Enumerable.Range(0, n / 2 + 1).Select(k =>
            {
                var f = .5 * k; var std = 1e-6 * noise * NoiseMultiplier(f);
                var measured = Structure.Response(1, f) + std / Math.Sqrt(2) * new Complex(Gaussian(), Gaussian());
                var omega2 = Math.Pow(2 * Math.PI * f, 2); var h = -omega2 * measured;
                return new SpectralDensity(1, h.Magnitude * h.Magnitude + averages * Math.Pow(omega2 * std, 2), h);
            }));
        return new(spectrum, 20, 400);
    }
    public static IReadOnlyList<WeightedScanCase> Development { get; } = [
        new(new("dev-isolated-colored", [96], [.013], [1]), "step-mid"),
        new(new("dev-close-colored", [132, 139], [.018, .023], [1, -.65]), "rising"),
        new(new("dev-weak-colored", [65, 167, 287], [.012, .019, .025], [1, -.7, .025]), "low-band"),
        new(new("dev-five-colored", [47, 102, 176, 251, 337], [.013, .016, .021, .019, .026], [1, -.5, .8, -.3, .15]), "two-bands"),
        new(new("dev-broad-colored", [83, 224], [.07, .10], [1, .6]), "step-mid"),
        new(new("dev-edge-colored", [24, 121, 395], [.025, .016, .019], [.5, 1, .5]), "rising"),
        new(new("dev-noise-colored", [], [], []), "two-bands"),
        new(new("dev-coherent-colored", [], [], [], Interference: true), "low-band")
    ];
    public static IReadOnlyList<WeightedScanCase> Validation { get; } = [
        new(new("validation-close-three", [108, 115, 125], [.014, .024, .018], [1, -.55, .45], true), "held-smooth"),
        new(new("validation-weak-four", [61, 148, 225, 321], [.017, .014, .028, .016], [.7, -.025, 1, -.35], true), "held-falling"),
        new(new("validation-six", [41, 88, 153, 201, 281, 357], [.018, .012, .022, .017, .014, .024], [.9, -.45, .65, -.55, .35, .2], true), "held-upper"),
        new(new("validation-edge-broad", [27, 178, 388], [.055, .085, .023], [.6, 1, -.45], true), "held-smooth"),
        new(new("validation-noise-colored", [], [], [], true), "held-falling"),
        new(new("validation-coherent-colored", [], [], [], true, true), "held-upper")
    ];
}
