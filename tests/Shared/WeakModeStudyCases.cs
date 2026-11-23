using System.Numerics;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Signals;

namespace ModalTesting.TestSupport;

public sealed record WeakInputCondition(string Name, int SegmentLength, int Averages, double NoiseScale)
{
    public double DurationSeconds => SegmentLength * Averages / 1024d;
    public double BinSpacingHz => 1024d / SegmentLength;
    public double ExpectedStdScale => NoiseScale * Math.Sqrt(64d / Averages);
    public static IReadOnlyList<WeakInputCondition> All { get; } = [
        new("baseline", 2048, 64, 1), new("quieter-output", 2048, 64, .25),
        new("more-averages", 2048, 256, 1), new("finer-same-duration", 4096, 32, 1), new("finer-same-averages", 4096, 64, 1)
    ];
    public SignalTransferInput Covariance(IteratedScanCase profile, double noise, int seed)
    {
        var header = SignalTransferFixture.Header(); var options = SignalTransferFixture.Options(header, (long)SegmentLength * Averages) with { SegmentLength = SegmentLength };
        var random = new Random(seed);
        double Gaussian() => Math.Sqrt(-2 * Math.Log(1 - random.NextDouble())) * Math.Cos(2 * Math.PI * random.NextDouble());
        var spectrum = new SignalTransferSpectrum(new(header, new(options.SampleCount, header.StartedUtc.AddSeconds(DurationSeconds), SignalCompletion.Stopped, ""),
            options, 1, new string('F', 64), 0, 0), Enumerable.Range(0, SegmentLength / 2 + 1).Select(k =>
            {
                var f = BinSpacingHz * k; var std = 1e-6 * noise * profile.NoiseMultiplier(f) * ExpectedStdScale;
                var measured = profile.Structure.Response(1, f) + std / Math.Sqrt(2) * new Complex(Gaussian(), Gaussian());
                var omega2 = Math.Pow(2 * Math.PI * f, 2); var h = -omega2 * measured;
                return new SpectralDensity(1, h.Magnitude * h.Magnitude + Averages * Math.Pow(omega2 * std, 2), h);
            }));
        return new(spectrum, 20, 400);
    }
}
