using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Signals;
using ModalTesting.Numerics.Signals;

namespace ModalTesting.TestSupport;

public sealed record RepeatabilityCase(int Group, string Name, string Domain, double Noise, int[] WeakTruthIndices)
{
    public const int Repetitions = 12;
    public int Seed(int repetition) => repetition is >= 0 and < Repetitions ? 620003 + 1000 * Group + 37 * repetition : throw new ArgumentOutOfRangeException(nameof(repetition));
    private IteratedScanCase? Profile => Name switch
    {
        "weak-low" => IteratedScanCase.Validation.Single(c => c.Structure.Name == "sk-weak-low"),
        "weak-high" => IteratedScanCase.Validation.Single(c => c.Structure.Name == "sk-weak-high"),
        "close-three" => IteratedScanCase.Validation.Single(c => c.Structure.Name == "sk-close-three"),
        _ => null
    };
    public EvaluationPole[] Truth => Profile?.Structure.TruthModes ?? (Name is "periodic-four" or "finite-eight-impacts"
        ? NoisySharedFixture.Frequencies.Select((f, i) => new EvaluationPole(f, NoisySharedFixture.Damping[i])).ToArray() : []);

    public async Task<SignalTransferInput> CreateAsync(int seed)
    {
        if (Domain == "finite-impacts")
        {
            var reader = new FiniteModalImpactFixture(seed, Noise); var analyzer = new SignalImpactAnalyzer();
            var detected = await analyzer.DetectAsync(reader, reader.Options, [1], new(10, 128));
            if (detected.Candidates.Count != 8 || detected.Candidates.Any(c => !c.CanAccept))
                throw new ArgumentException("Expected eight acceptable independent impacts: " + string.Join(";", detected.Candidates.Select(c => c.Quality)));
            var review = new SignalImpactReview(detected.Settings, detected.Responses,
                detected.Candidates.Select(c => c with { Decision = ImpactDecision.Accepted }).ToArray());
            var spectrum = (await analyzer.AnalyzeAsync(reader, reader.Options, review))[0];
            if (spectrum.Source.AverageCount != 8) throw new ArgumentException("Unexpected impact average count.");
            return new(spectrum, 20, 400);
        }
        var profile = Profile;
        var coherent = new DiverseModalCase("repeat-coherent-control", [], [], [], Interference: true);
        var continuous = new ControlledTimeTransferFixture(Noise, seed, onlyNoise: Name == "pure-noise",
            response: profile is not null ? profile.Structure.Response : Name == "coherent-control" ? coherent.Response : NoisySharedFixture.Truth,
            noiseShape: profile is not null ? profile.NoiseMultiplier : _ => 1);
        return new((await new SignalTransferAnalyzer().AnalyzeAsync(continuous, continuous.Options, [1]))[0], 20, 400);
    }

    public static IReadOnlyList<RepeatabilityCase> All { get; } = Build();
    private static IReadOnlyList<RepeatabilityCase> Build()
    {
        var cases = new List<RepeatabilityCase>();
        foreach (var name in new[] { "periodic-four", "weak-low", "weak-high", "close-three", "pure-noise", "coherent-control" })
            foreach (var noise in new[] { .00075, .003, .007 })
                cases.Add(new(cases.Count, name, "periodic-h1", noise, name is "periodic-four" or "weak-high" ? [3] : name == "weak-low" ? [0] : []));
        foreach (var noise in new[] { .00001, .00003 }) cases.Add(new(cases.Count, "finite-eight-impacts", "finite-impacts", noise, [3]));
        return cases.AsReadOnly();
    }
}
