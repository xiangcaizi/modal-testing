using System.Numerics;
using ModalTesting.Core.Models;
using ModalTesting.Core.Units;
using ModalTesting.Numerics.ModalFitting;
using ModalTesting.Storage.Formats;
using Xunit.Abstractions;

namespace ModalTesting.Numerics.Tests;

public sealed class JointModeFitterTests(ITestOutputHelper output)
{
    // Independent dimensional spring equation, including opposite response directions.
    private static FrequencyResponse Spring(double[] frequencies, double noise = 0, double scale = 1, bool nonuniform = false)
    {
        var random = new Random(317); var samples = new List<FrfSample>();
        for (var i = 0; i <= 600; i++)
        {
            var f = 350 + 300 * Math.Pow(i / 600d, nonuniform ? 1.1 : 1); var w = 2 * Math.PI * f;
            var h = new Complex(2e-9, -1e-9);
            for (var j = 0; j < frequencies.Length; j++)
            {
                var wn = 2 * Math.PI * frequencies[j]; var mass = 2 + j * .5; var damping = .02 - j * .002;
                h += (j % 2 == 0 ? 1 : -1) / new Complex(mass * (wn * wn - w * w), 2 * damping * mass * wn * w);
            }
            h += noise * new Complex(random.NextDouble() - .5, random.NextDouble() - .5);
            samples.Add(new(f, h * scale));
        }
        return new(samples, FrfUnit.MetresPerNewton, UnitOrigin.FileHeader, "independent-multiple-springs");
    }
    [Theory]
    [InlineData(2, false)] [InlineData(2, true)] [InlineData(3, false)] [InlineData(4, false)]
    public void RecoversJointModesWithSignedResiduesAndBackground(int count, bool close)
    {
        var truth = close ? new[] { 498d, 506 } : count switch { 2 => [480d, 520], 3 => [440d, 500, 560], _ => [400d, 460, 525, 590] };
        var input = Spring(truth); var seeds = truth.Select((f, i) => f + (i % 2 == 0 ? -3 : 3)).ToArray();
        var fit = new JointModeFitter().Fit(input, 350, 650, seeds);
        output.WriteLine($"{count} modes close={close}: {string.Join(", ", fit.Modes.Select(m => $"{m.FrequencyHz:G10}/{m.DampingPercent:G10}%"))}; error={fit.RelativeError:G6}");
        Assert.Equal(count, fit.Modes.Count); Assert.InRange(fit.RelativeError, 0, 1e-6);
        for (var i = 0; i < count; i++)
        {
            Assert.InRange(Math.Abs(fit.Modes[i].FrequencyHz / truth[i] - 1), 0, 1e-6);
            Assert.InRange(Math.Abs(fit.Modes[i].DampingRatio / (.02 - i * .002) - 1), 0, 1e-5);
            var b = (i % 2 == 0 ? 1 : -1) / ((2 + i * .5) * Math.Pow(2 * Math.PI * truth[i], 2));
            Assert.InRange(Math.Abs(fit.Modes[i].StaticCompliance / b - 1), 0, 1e-5);
        }
        Assert.InRange((fit.Background - new Complex(2e-9, -1e-9)).Magnitude, 0, 1e-12);
        if (close) Assert.Contains(fit.Warnings, w => w.Contains("重叠"));
    }
    [Theory]
    [InlineData(1e-80)] [InlineData(1e80)]
    public void ScalingAndNonuniformFrequencyGridAreSupported(double scale)
    {
        var fit = new JointModeFitter().Fit(Spring([480, 520], scale: scale, nonuniform: true), 350, 650, [475, 525]);
        Assert.InRange(fit.RelativeError, 0, 1e-6); Assert.InRange(fit.Modes[0].FrequencyHz, 479.999, 480.001);
    }
    [Fact]
    public void NoiseDoesNotPreventRecoveryOfResolvableModes()
    {
        var fit = new JointModeFitter().Fit(Spring([480, 520], noise: 1e-8), 350, 650, [475, 525]);
        Assert.InRange(fit.Modes[0].FrequencyHz, 479.9, 480.1); Assert.InRange(fit.Modes[1].FrequencyHz, 519.9, 520.1);
        Assert.InRange(fit.Modes[0].DampingRatio, .019, .021); Assert.InRange(fit.Modes[1].DampingRatio, .017, .019);
        Assert.InRange(fit.RelativeError, 0, .02);
    }
    [Fact]
    public async Task ExistingIndependentOverlapFixtureFitsJointlyAndImprovesSingleModeResidual()
    {
        var input = (await new FrfReader().ReadFileAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", "overlapping-modes.frf"))).ResolveUnit();
        var single = new IsolatedModeFitter().Fit(input, 350, 650);
        var joint = new JointModeFitter().Fit(input, 350, 650, [470, 530]);
        Assert.InRange(joint.Modes[0].FrequencyHz, 479.999, 480.001); Assert.InRange(joint.Modes[1].FrequencyHz, 519.999, 520.001);
        Assert.InRange(joint.RelativeError, 0, 1e-6); Assert.True(single.RelativeError > .05);
    }
    [Fact]
    public void InvalidSeedsUnitsFlatDataAndCancellationAreRejected()
    {
        var input = Spring([480, 520]); var fitter = new JointModeFitter();
        foreach (var seeds in new[] { new[] { 480d }, new[] { 480d, 480 }, new[] { 520d, 480 }, new[] { 350d, 520 }, new[] { double.NaN, 520 } })
            Assert.Throws<ArgumentException>(() => fitter.Fit(input, 350, 650, seeds));
        Assert.Throws<ArgumentException>(() => fitter.Fit(new(input.Samples, FrfUnit.AccelerationPerNewton, UnitOrigin.FileHeader, "bad quantity"), 350, 650, [480, 520]));
        Assert.Throws<ArgumentException>(() => fitter.Fit(new(input.Samples.Select(s => new FrfSample(s.FrequencyHz, Complex.One)), FrfUnit.MetresPerNewton, UnitOrigin.FileHeader, "flat"), 350, 650, [480, 520]));
        Assert.Throws<OperationCanceledException>(() => fitter.Fit(input, 350, 650, [480, 520], new CancellationToken(true)));
    }
    [Fact]
    public void AddingUnsupportedModeToSingleModeDataDoesNotClaimSuccess() =>
        Assert.Throws<ArgumentException>(() => new JointModeFitter().Fit(Spring([480]), 350, 650, [475, 540]));

    [Theory]
    [InlineData("joint-close.frf", .00001, .0001)]
    [InlineData("joint-noisy.frf", .001, .03)]
    [InlineData("joint-four.frf", .00001, .0001)]
    public async Task IndependentPythonSamplesMatchManifestAndRecoverModes(string filename, double frequencyTolerance, double dampingTolerance)
    {
        using var manifest = System.Text.Json.JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", "joint-manifest.json")));
        var entry = manifest.RootElement.GetProperty("files").EnumerateArray().Single(e => e.GetProperty("file").GetString() == filename);
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", filename);
        Assert.Equal(entry.GetProperty("sha256").GetString(), Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(await File.ReadAllBytesAsync(path))).ToLowerInvariant());
        var truth = entry.GetProperty("modes").EnumerateArray().ToArray();
        var seeds = truth.Select((m, i) => m.GetProperty("frequency_hz").GetDouble() + (i % 2 == 0 ? -3 : 3)).ToArray();
        var input = (await new FrfReader().ReadFileAsync(path)).ResolveUnit(); var fit = new JointModeFitter().Fit(input, 350, 650, seeds);
        for (var i = 0; i < truth.Length; i++)
        {
            Assert.InRange(Math.Abs(fit.Modes[i].FrequencyHz / truth[i].GetProperty("frequency_hz").GetDouble() - 1), 0, frequencyTolerance);
            Assert.InRange(Math.Abs(fit.Modes[i].DampingRatio / truth[i].GetProperty("damping_ratio").GetDouble() - 1), 0, dampingTolerance);
        }
        output.WriteLine($"{filename}: {string.Join(", ", fit.Modes.Select(m => $"{m.FrequencyHz:G10}Hz/{m.DampingPercent:G9}%"))}; error={fit.RelativeErrorPercent:G9}%");
    }
}
