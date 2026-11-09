using System.Numerics;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Models;
using ModalTesting.Core.Signals;

namespace ModalTesting.TestSupport;

public static class SignalTransferFixture
{
    public const int N = 1024;
    public static Complex Receptance(double f, double gain = 1) => gain * 1e-5 / new Complex(1 - Math.Pow(f / 120, 2), 2 * .02 * f / 120);
    public static Complex Accelerance(double f, double gain = 1) => -Math.Pow(2 * Math.PI * f, 2) * Receptance(f, gain);
    public static SignalHeader Header()
    {
        var channels = Enumerable.Range(0, 3).Select(i => new SignalChannel(i == 2 ? "力参考" : "响应 " + (i + 1), "fixture/" + i, "V", "DC", 10, 0)).ToArray();
        var header = new SignalHeader(Guid.NewGuid(), DateTimeOffset.UtcNow, SignalOrigin.Simulation, "Analytical multi-response", "TEST", N, N, channels);
        var setup = new SignalSetup(Guid.NewGuid(), 1, channels.Select((c, i) => new SignalChannelSetup(Guid.NewGuid(), c.Name, "P" + i,
            MeasurementDirection.PositiveZ, i == 2 ? SignalChannelRole.Reference : SignalChannelRole.Response,
            new(Guid.NewGuid(), Guid.NewGuid(), c.Name, "", "", "Z", 1, i == 2
                ? new(SignalSensorKind.Force, 20, SignalSensitivityUnit.MillivoltsPerNewton, SignalOutputUnit.Newton)
                : new(SignalSensorKind.Acceleration, 100, SignalSensitivityUnit.MillivoltsPerG, SignalOutputUnit.G)), c.PhysicalChannel)).ToArray());
        return header.WithSetup(setup);
    }
    public static SignalAnalysisOptions Options(SignalHeader header, long count = N * 3 + 17) => new(2, 0, count, N, 0, SignalWindow.Rectangular, true,
        SignalCalibrationSet.From(Enumerable.Range(0, 3).Select(header.RecordedCalibration).ToArray()));
    public static SignalTransferSpectrum Spectrum(int response = 0)
    {
        var header = Header(); var options = Options(header);
        return new(new(header, new(options.SampleCount, DateTimeOffset.UtcNow, SignalCompletion.Stopped, ""), options, response, new string('A', 64), 0, 0),
            Enumerable.Range(0, N / 2 + 1).Select(k =>
            { var h = Accelerance(k, response == 0 ? 1 : -.6); return k is >= 70 and <= 170 ? new SpectralDensity(1, h.Magnitude * h.Magnitude, h) : new SpectralDensity(); }));
    }
    public sealed class Reader(int periods = 3, int tail = 17, bool dualMode = false) : ISignalReader
    {
        public SignalHeader Header { get; } = SignalTransferFixture.Header();
        public long SampleCount => N * periods + tail;
        public SignalFooter Footer => new(SampleCount, Header.StartedUtc.AddSeconds(5), SignalCompletion.Stopped, "");
        public int LargestRead { get; private set; }
        public double[][] Values { get; } = MakeValues(periods, tail, dualMode);
        public Task<double[]> ReadChannelAsync(int channel, long start, int count, CancellationToken token = default)
        { token.ThrowIfCancellationRequested(); LargestRead = Math.Max(LargestRead, count); return Task.FromResult(Values[channel].AsSpan((int)start, count).ToArray()); }
        private static double[][] MakeValues(int periods, int tail, bool dualMode)
        {
            var values = Enumerable.Range(0, 3).Select(_ => new double[N * periods + tail]).ToArray();
            for (var t = 0; t < N; t++)
            {
                for (var k = 70; k <= (dualMode ? 230 : 170); k++)
                {
                    var wave = Complex.FromPolarCoordinates(.01, 2 * Math.PI * k * t / N + k * k * .17);
                    var h = Accelerance(k) + (dualMode ? -Math.Pow(2 * Math.PI * k, 2) * .5e-5 / new Complex(1 - Math.Pow(k / 175d, 2), 2 * .025 * k / 175) : Complex.Zero);
                    values[2][t] += wave.Real * .02;
                    values[0][t] += (wave * h).Real * .1 / SignalCalibration.StandardGravity;
                    values[1][t] += (wave * h * -.6).Real * .1 / SignalCalibration.StandardGravity;
                }
            }
            for (var c = 0; c < 3; c++) for (var t = N; t < values[c].Length; t++) values[c][t] = values[c][t % N];
            return values;
        }
    }
}
