using Complex = System.Numerics.Complex;
using MathNet.Numerics.LinearAlgebra;
using ModalTesting.Core.Models;
using ModalTesting.Core.Signals;
using ModalTesting.Numerics.ModalFitting;
using ModalTesting.TestSupport;

namespace ModalTesting.Numerics.Tests;
public sealed class WeightedLscfExperimentTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(.01)]
    public void ConstantWeightsReproduceProductionOrdersAndPoles(double noise)
    {
        var input = AdvancedModalIdentifierTests.Fixture([70, 145, 152, 240, 335], noise: noise); var options = new ModalScanOptions(10, 500, 4, 20);
        var baseline = AdvancedModalIdentifier.Scan(input, options);
        var weighted = WeightedLscfExperiment.Scan(input, options, Enumerable.Repeat(37d, baseline.Band.Count).ToArray());
        Assert.Equal(baseline.Poles, weighted.Poles);
        Assert.Equal(baseline.Orders.Select(o => (o.EffectiveRank, o.ExcludedPoles, o.Failure)), weighted.Orders.Select(o => (o.EffectiveRank, o.ExcludedPoles, o.Failure)));
        Assert.Equal(AdvancedModalIdentifier.Suggest(baseline), AdvancedModalIdentifier.Suggest(weighted));
    }
    [Fact]
    public void ProjectedWeightedFitAgreesWithIndependentFullEquationLeastSquares()
    {
        var band = AdvancedModalIdentifierTests.Fixture([100, 240], noise: .01).Samples.Where((_, i) => i % 10 == 0).ToArray();
        const int p = 4; const double dt = .45 / 500; var n = band.Length;
        var weights = band.Select(s => 1 / (1 + Math.Pow(s.FrequencyHz / 80, 2))).ToArray();
        var actual = WeightedLscfExperiment.FitDenominator(band, p, dt, weights);
        var design = Matrix<double>.Build.Dense(2 * n, 2 * p + 1); var rhs = Vector<double>.Build.Dense(2 * n); var scale = band.Max(s => s.Magnitude);
        for (var k = 0; k < n; k++)
        {
            for (var r = 0; r <= p; r++)
            {
                var z = Complex.FromPolarCoordinates(weights[k], 2 * Math.PI * band[k].FrequencyHz * dt * r);
                design[k, r] = z.Real; design[k + n, r] = z.Imaginary;
                var h = band[k].Value / scale * z;
                if (r < p) { design[k, p + 1 + r] = -h.Real; design[k + n, p + 1 + r] = -h.Imaginary; }
                else { rhs[k] = h.Real; rhs[k + n] = h.Imaginary; }
            }
        }
        var direct = design.Svd(true).Solve(rhs).ToArray().Skip(p + 1).ToArray();
        Assert.Equal(p, actual.Rank);
        for (var j = 0; j < p; j++) Assert.InRange(Math.Abs(actual.Coefficients[j] - direct[j]), 0, 1e-8);
    }
    [Fact]
    public void WeightingUsesTrainingNoiseOnlyAndIsInsensitiveToCommonWeightScale()
    {
        var input = WeightedScanCase.Development[0].Covariance(.003, 17); var options = new ModalScanOptions(20, 400, 4, 12);
        var baseline = AdvancedModalIdentifier.Scan(input.Response, options); var evidence = WeightedLscfExperiment.Weights(baseline, input);
        Assert.Null(evidence.Unavailable); Assert.NotNull(evidence.RowWeights); Assert.Equal(baseline.Band.Count, evidence.RowWeights.Length);
        Assert.InRange(evidence.RowWeights.Min(), .001, .1); Assert.Equal(1, evidence.RowWeights.Max());
        var a = WeightedLscfExperiment.Scan(input.Response, options, evidence.RowWeights);
        var b = WeightedLscfExperiment.Scan(input.Response, options, evidence.RowWeights.Select(w => w * 16).ToArray());
        Assert.Equal(a.Poles, b.Poles); Assert.Same(input.Response, a.Input);
    }
    [Fact]
    public void MissingUnusableAndWrongSourceNoiseCannotBecomeWeights()
    {
        var input = WeightedScanCase.Development[0].Covariance(.003, 17); var baseline = AdvancedModalIdentifier.Scan(input.Response, new(20, 400, 4, 8));
        Assert.NotNull(WeightedLscfExperiment.Weights(baseline, null).Unavailable);
        var s = input.Spectrum; var few = new SignalTransferSpectrum(s.Source with { Options = s.Source.Options with { SampleCount = 2048 } }, s.Bins.Select(b => b.Density));
        var fewInput = new SignalTransferInput(few, 20, 400); var fewBaseline = AdvancedModalIdentifier.Scan(fewInput.Response, baseline.Options);
        Assert.Contains("少于 4", WeightedLscfExperiment.Weights(fewBaseline, fewInput).Unavailable);
        Assert.Throws<ArgumentException>(() => WeightedLscfExperiment.Weights(baseline, WeightedScanCase.Development[0].Covariance(.003, 18)));
        var zero = new SignalTransferSpectrum(s.Source, s.Bins.Select(b => new ModalTesting.Core.Acquisition.SpectralDensity(b.Density.Force, b.H1!.Value.Magnitude * b.H1.Value.Magnitude * b.Density.Force, b.Density.Cross)));
        var zeroInput = new SignalTransferInput(zero, 20, 400); var zeroBaseline = AdvancedModalIdentifier.Scan(zeroInput.Response, baseline.Options);
        Assert.NotNull(WeightedLscfExperiment.Weights(zeroBaseline, zeroInput).Unavailable);
    }
    [Fact]
    public void InvalidWeightsAndCancellationDoNotReturnAPartialScan()
    {
        var input = AdvancedModalIdentifierTests.Fixture([100, 200]); var options = new ModalScanOptions(10, 500, 4, 12); var n = input.Samples.Count;
        Assert.Throws<ArgumentException>(() => WeightedLscfExperiment.Scan(input, options, new double[n]));
        Assert.Throws<ArgumentException>(() => WeightedLscfExperiment.Scan(input, options, [1]));
        var weights = Enumerable.Repeat(1d, n).ToArray(); weights[4] = double.NaN;
        Assert.Throws<ArgumentException>(() => WeightedLscfExperiment.Scan(input, options, weights));
        using var cancel = new CancellationTokenSource();
        Assert.Throws<OperationCanceledException>(() => WeightedLscfExperiment.Scan(input, options, Enumerable.Repeat(1d, n).ToArray(), cancel.Token, new InlineProgress(_ => cancel.Cancel())));
    }
    private sealed class InlineProgress(Action<int> action) : IProgress<int> { public void Report(int value) => action(value); }
}
