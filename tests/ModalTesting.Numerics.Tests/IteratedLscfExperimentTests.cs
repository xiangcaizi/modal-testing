using Complex = System.Numerics.Complex;
using MathNet.Numerics.LinearAlgebra;
using ModalTesting.Core.Models;
using ModalTesting.Core.Units;
using ModalTesting.TestSupport;

namespace ModalTesting.Numerics.Tests;

public sealed class IteratedLscfExperimentTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(.003)]
    public void ZeroUpdatesReproduceFrozenWeightedScan(double noise)
    {
        var input = AdvancedModalIdentifierTests.Fixture([93, 157, 248], noise: noise); var options = new ModalScanOptions(10, 500, 4, 12);
        var weights = input.Samples.Select(s => 1 / (1 + s.FrequencyHz / 80)).ToArray();
        var expected = WeightedLscfExperiment.Scan(input, options, weights);
        var actual = IteratedLscfExperiment.Scan(input, options, weights, updates: 0);
        Assert.Null(actual.Failure); Assert.NotNull(actual.Result); Assert.Equal(expected.Poles, actual.Result.Poles);
        Assert.Equal(expected.Orders.Select(o => o.EffectiveRank), actual.Result.Orders.Select(o => o.EffectiveRank));
        Assert.All(actual.Trace, t => Assert.Equal(0, t.SelectedIteration));
    }
    [Fact]
    public void OriginalFrfObjectiveMatchesIndependentFullSvdSolve()
    {
        var band = AdvancedModalIdentifierTests.Fixture([93, 248], noise: .01).Samples.Where((_, i) => i % 10 == 0).ToArray();
        double[] a = [.8, -1.4]; const double dt = .45 / 500;
        var weights = band.Select(s => 1 / (1 + s.FrequencyHz / 75)).ToArray();
        var design = Matrix<double>.Build.Dense(2 * band.Length, 3); var rhs = Vector<double>.Build.Dense(2 * band.Length);
        for (var k = 0; k < band.Length; k++)
        {
            var z = Complex.FromPolarCoordinates(1, 2 * Math.PI * band[k].FrequencyHz * dt); var denominator = z * z + a[1] * z + a[0];
            for (var j = 0; j < 3; j++)
            {
                var v = Complex.Pow(z, j) / denominator * weights[k]; design[k, j] = v.Real; design[k + band.Length, j] = v.Imaginary;
            }
            rhs[k] = band[k].Value.Real * weights[k]; rhs[k + band.Length] = band[k].Value.Imaginary * weights[k];
        }
        var direct = (design * design.Svd(true).Solve(rhs) - rhs).L2Norm() / rhs.L2Norm();
        var actual = IteratedLscfExperiment.Objective(band, a, dt, weights);
        Assert.Equal(3, actual.Rank); Assert.InRange(Math.Abs(direct - actual.Error), 0, 1e-12);
    }
    [Fact]
    public void ExactDigitalRationalModelHasZeroOriginalFrfResidual()
    {
        const double dt = .45 / 400; const double radius = .97;
        double[] a = [radius * radius, -2 * radius * Math.Cos(2 * Math.PI * 120 * dt)];
        var band = Enumerable.Range(40, 761).Select(i =>
        {
            var f = .5 * i; var z = Complex.FromPolarCoordinates(1, 2 * Math.PI * f * dt);
            return new FrfSample(f, (2e-9 - 1e-9 * z + .5e-9 * z * z) / (z * z + a[1] * z + a[0]));
        }).ToArray();
        var weights = band.Select(s => 1 / (1 + s.FrequencyHz / 60)).ToArray();
        Assert.InRange(IteratedLscfExperiment.Objective(band, a, dt, weights).Error, 0, 1e-12);
    }
    [Fact]
    public void DenominatorFloorIsFiniteAndInvariantToCommonScales()
    {
        var a = IteratedLscfExperiment.Reweight([1, .5, .25], [0, 1e-8, 1]);
        var b = IteratedLscfExperiment.Reweight([16, 8, 4], [0, 1e-5, 1000]);
        Assert.Equal(2, a.Floored); Assert.Equal(a.Weights, b.Weights); Assert.Equal(1, a.Weights.Max());
        Assert.All(a.Weights, v => Assert.True(double.IsFinite(v) && v > 0));
        Assert.Throws<ArgumentException>(() => IteratedLscfExperiment.Reweight([1, 1], [0, 0]));
        Assert.Throws<ArgumentException>(() => IteratedLscfExperiment.Reweight([1], [double.NaN]));
    }
    [Fact]
    public void BestIterateUsesMinimumTrainingObjectiveWithoutChangingInput()
    {
        var input = WeightedScanCase.Development[2].Covariance(.006, 271); var options = new ModalScanOptions(20, 400, 4, 10);
        var baseScan = WeightedLscfExperiment.Scan(input.Response, options, Enumerable.Repeat(1d, input.Response.Samples.Count).ToArray());
        var weights = WeightedLscfExperiment.Weights(baseScan, input).RowWeights!;
        var a = IteratedLscfExperiment.Scan(input.Response, options, weights);
        var b = IteratedLscfExperiment.Scan(input.Response, options, weights.Select(w => 16 * w).ToArray());
        Assert.Null(a.Failure); Assert.NotNull(a.Result); Assert.NotNull(b.Result); Assert.Same(input.Response, a.Result.Input);
        Assert.Equal(a.Result.Poles, b.Result.Poles);
        foreach (var t in a.Trace)
        {
            Assert.Equal(IteratedLscfExperiment.Updates + 1, t.Steps.Count);
            Assert.All(t.Steps, s => Assert.Null(s.Failure));
            var selected = t.Steps.Single(s => s.Iteration == t.SelectedIteration);
            Assert.Equal(t.Steps.Min(s => s.Objective), selected.Objective);
            Assert.True(selected.Objective <= t.Steps[0].Objective);
        }
    }
    [Fact]
    public void SingularOriginalDenominatorIsRejectedInsteadOfScoredWithAFloor()
    {
        const double dt = .001; const double frequency = 100;
        var band = new[] { new FrfSample(frequency, Complex.One), new FrfSample(200, Complex.One) };
        Assert.Throws<ArgumentException>(() => IteratedLscfExperiment.Objective(band, [1, -2 * Math.Cos(2 * Math.PI * frequency * dt)], dt, [1, 1]));
    }
    [Fact]
    public void InvalidWeightsAndMidScanCancellationCannotReturnPartialSuccess()
    {
        var input = AdvancedModalIdentifierTests.Fixture([100, 200]); var options = new ModalScanOptions(10, 500, 4, 10);
        var weights = Enumerable.Repeat(1d, input.Samples.Count).ToArray();
        Assert.Throws<ArgumentException>(() => IteratedLscfExperiment.Scan(input, options, [1]));
        Assert.Throws<ArgumentException>(() => IteratedLscfExperiment.Scan(input, options, weights, updates: 7));
        using var cancel = new CancellationTokenSource();
        Assert.Throws<OperationCanceledException>(() => IteratedLscfExperiment.Scan(input, options, weights, cancel.Token, new InlineProgress(_ => cancel.Cancel())));
        weights[3] = double.NaN;
        Assert.Throws<ArgumentException>(() => IteratedLscfExperiment.Scan(input, options, weights));
    }
    private sealed class InlineProgress(Action<int> action) : IProgress<int> { public void Report(int value) => action(value); }
}
