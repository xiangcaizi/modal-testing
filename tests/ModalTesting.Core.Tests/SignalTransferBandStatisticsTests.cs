using System.Numerics;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Signals;

namespace ModalTesting.Core.Tests;

public sealed class SignalTransferBandStatisticsTests
{
    public static IEnumerable<object?[]> Cases()
    {
        yield return [new double?[] { }, null, null];
        yield return [new double?[] { null, null }, null, null];
        yield return [new double?[] { null, 0, null }, 0d, 0d];
        yield return [new double?[] { 1, 0, .8, .2 }, 0d, .5d];
        yield return [new double?[] { .8, null, .2, 1 }, .2d, .8d];
        yield return [new double?[] { null, .2, .8, null }, .2d, .5d];
    }
    [Theory]
    [MemberData(nameof(Cases))]
    public void MedianUsesBothCentralValuesAndExcludesOnlyMissingValues(double?[] values, double? minimum, double? median)
    {
        var bins = values.Select((v, k) => new SpectralBin(k, new(1, 1, Complex.Zero), v.HasValue ? Complex.Zero : null, v));
        var actual = SignalTransferBandStatistics.Calculate(bins);
        Assert.Equal(values.Length, actual.BinCount);
        Assert.Equal(values.Count(v => v is null), actual.MissingH1Count);
        Assert.Equal(values.Count(v => v is not null), actual.CoherenceCount);
        Assert.Equal(minimum, actual.MinimumCoherence); Assert.Equal(median, actual.MedianCoherence);
    }
}
