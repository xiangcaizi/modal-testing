using ModalTesting.Core.Signals;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Models;

namespace ModalTesting.Storage.Projects;

internal sealed record WorkbenchDocument(bool ModalWorkflow, int Page, int FrequencySource, Guid? FrequencyRecordId,
    FrequencyDraftDocument[] FrequencyDrafts, SignalPlotState[] SignalViews,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] SignalBackgroundState? Background = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] LiveImpactCaptureDraft? LiveImpact = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] int? CommonMethod = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] SingleAnalysisNavigation[]? SingleAnalysis = null);
internal sealed record FrequencyDraftDocument(SignalHeader Header, long Samples, SignalAnalysisOptions Options,
    FrequencyDraftSettings Settings, SignalImpactReview? Review, DraftSpectrumDocument[] Results);
internal sealed record DraftSpectrumDocument(string Algorithm, string Fingerprint, SignalTransferSource Source, SpectralDensityDocument[] Densities);

public sealed partial class ProjectStore
{
    private static WorkbenchDocument? ToDocument(ProjectWorkbenchState? state) => state is null ? null : new(state.ModalWorkflow, state.Page,
        state.FrequencySource, state.FrequencyRecordId, state.FrequencyDrafts.Select(d => new FrequencyDraftDocument(d.Header, d.Samples, d.Options,
            d.Settings, d.Review, d.Results.Select(r => new DraftSpectrumDocument(r.AlgorithmId, r.Fingerprint, r.Source,
                r.Bins.Select(b => new SpectralDensityDocument(b.Density.Force, b.Density.Response, b.Density.Cross.Real, b.Density.Cross.Imaginary)).ToArray())).ToArray())).ToArray(), state.SignalViews.ToArray(), state.Background, state.LiveImpact, state.CommonMethod,
                state.SingleAnalysis.Count == 0 ? null : state.SingleAnalysis.ToArray());
    private static ProjectWorkbenchState? FromDocument(WorkbenchDocument? state)
    {
        if (state is null) return null;
        if (state.FrequencyDrafts is null || state.SignalViews is null || state.FrequencyDrafts.Length > ProjectSignals.MaximumRecords ||
            state.FrequencyDrafts.Any(d => d is null || d.Results is null || d.Results.Length > 63)) throw new FormatException("频响草稿清单无效。");
        return new(state.ModalWorkflow, state.Page, state.FrequencySource, state.FrequencyRecordId,
            state.FrequencyDrafts.Select(d => new FrequencyAnalysisDraft(d.Header, d.Samples, d.Options, d.Settings, d.Review, d.Results.Select(r =>
            {
                if (r?.Source is null || r.Densities is null || r.Densities.Any(b => b is null)) throw new FormatException("草稿谱数据缺失。");
                var spectrum = new SignalTransferSpectrum(r.Source, r.Densities.Select(b => new SpectralDensity(b.Force, b.Response, new(b.CrossReal, b.CrossImaginary))));
                if (r.Algorithm != spectrum.AlgorithmId || r.Fingerprint != spectrum.Fingerprint) throw new FormatException("草稿谱数据或来源指纹不一致。");
                return spectrum;
            }).ToArray())).ToArray(), state.SignalViews, state.Background, state.LiveImpact, state.CommonMethod, state.SingleAnalysis);
    }
}
