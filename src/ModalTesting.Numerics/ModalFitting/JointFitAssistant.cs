using ModalTesting.Core.Models;

namespace ModalTesting.Numerics.ModalFitting;

public sealed class JointFitAssistant
{
    public Task<JointFitAssessment> AnalyzeAsync(FrequencyResponse input, double low, double high, CancellationToken token = default) =>
        Task.Run(() =>
        {
            var seeds = new ModalCandidateFinder().Find(input, low, high, token);
            var fit = new JointModeFitter().Fit(input, low, high, seeds, token);
            return Assess(fit, true, token);
        }, token);

    public Task<JointFitAssessment> AssessAsync(MultiModeFitResult baseline, bool automaticSeeds = false, CancellationToken token = default) =>
        Task.Run(() => Assess(baseline, automaticSeeds, token), token);

    private static JointFitAssessment Assess(MultiModeFitResult baseline, bool automatic, CancellationToken token)
    {
        var trials = new List<JointFitTrial>();
        foreach (var kind in Enum.GetValues<JointTrialKind>())
        {
            token.ThrowIfCancellationRequested(); var settings = JointFitAssessment.Settings(baseline, kind);
            try
            {
                var points = baseline.Input.Samples.Where(s => s.FrequencyHz >= settings.Low && s.FrequencyHz <= settings.High).ToArray();
                var search = baseline.SearchSettings?.ClipToBand(points[0].FrequencyHz, points[^1].FrequencyHz);
                var fit = new JointModeFitter().Fit(baseline.Input, settings.Low, settings.High, settings.Seeds, token, search);
                trials.Add(new(kind, fit, null));
            }
            catch (ArgumentException error) { trials.Add(new(kind, null, error.Message)); }
        }
        token.ThrowIfCancellationRequested(); return new(baseline, automatic, trials);
    }
}
