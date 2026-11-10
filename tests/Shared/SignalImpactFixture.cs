using System.Numerics;
using ModalTesting.Core.Signals;

namespace ModalTesting.TestSupport;

public static class SignalImpactFixture
{
    public static SignalAnalysisOptions Options(Reader reader) => SignalTransferFixture.Options(reader.Header, reader.SampleCount);
    public sealed class Reader : ISignalReader
    {
        public Reader(int count = 21500, int[]? triggers = null, bool modal = false)
        {
            Header = SignalTransferFixture.Header(); Values = Enumerable.Range(0, 3).Select(_ => new double[count]).ToArray();
            var hits = triggers ?? [16384, 18000, 20000];
            for (var j = 0; j < hits.Length; j++)
            {
                var trigger = hits[j]; var amplitude = j % 2 == 0 ? 40d : 25d;
                Values[2][trigger] = amplitude * .02;
                if (!modal) { Values[0][trigger] = amplitude * 2 * .1 / SignalCalibration.StandardGravity; Values[1][trigger] = -amplitude * .6 * .1 / SignalCalibration.StandardGravity; }
                else
                {
                    // Independent inverse DFT of the analytical accelerance, shifted to the trigger.
                    for (var t = 0; t < 1024; t++)
                    {
                        var index = trigger - 64 + t; if (index < 0 || index >= count) continue;
                        double y = 0;
                        for (var k = 1; k <= 512; k++)
                        {
                            var h = SignalTransferFixture.Accelerance(k);
                            if (k == 512) h = new(h.Real, 0);
                            y += (k == 512 ? 1 : 2) * (h * Complex.FromPolarCoordinates(1, 2 * Math.PI * k * (t - 64) / 1024)).Real / 1024;
                        }
                        Values[0][index] += y * amplitude * .1 / SignalCalibration.StandardGravity;
                        Values[1][index] -= .6 * y * amplitude * .1 / SignalCalibration.StandardGravity;
                    }
                }
            }
        }
        public SignalHeader Header { get; }
        public long SampleCount => Values[0].Length;
        public SignalFooter Footer => new(SampleCount, Header.StartedUtc.AddSeconds(SampleCount / Header.ActualRateHz), SignalCompletion.Stopped, "");
        public double[][] Values { get; }
        public int LargestRead { get; private set; }
        public Task<double[]> ReadChannelAsync(int channel, long start, int count, CancellationToken token = default)
        { token.ThrowIfCancellationRequested(); LargestRead = Math.Max(LargestRead, count); return Task.FromResult(Values[channel].AsSpan((int)start, count).ToArray()); }
    }
}
