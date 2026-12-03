using System.Globalization;
using System.Text.Json;
using ModalTesting.Core.Models;

namespace ModalTesting.Core.Signals;

public sealed record PlotViewRange(double MinimumX, double MaximumX, double MinimumY, double MaximumY)
{
    public void Validate()
    {
        if (!double.IsFinite(MinimumX) || !double.IsFinite(MaximumX) || MinimumX >= MaximumX ||
            !double.IsFinite(MinimumY) || !double.IsFinite(MaximumY) || MinimumY >= MaximumY)
            throw new ArgumentException("图表显示范围无效。");
    }
}
public sealed record SignalPlotState(Guid RecordId, PlotViewRange? Time, PlotViewRange? Spectrum);

// Text fields deliberately preserve incomplete edits. Computed results require valid, matching settings.
public sealed record FrequencyDraftSettings(int Reference, IReadOnlyList<int> Responses, bool Impact,
    string Threshold, string PreTrigger, string TailLimit, string PreLimit, string MinimumHz, string MaximumHz,
    string RejectReason, int Curve = 0, int ResultIndex = 0, int ImpactIndex = -1, int ImpactResponseIndex = 0,
    int Tab = 0, int ImpactTab = 0, int ChartTab = 0, PlotViewRange? H1View = null, PlotViewRange? CoherenceView = null);

public sealed class FrequencyAnalysisDraft
{
    public FrequencyAnalysisDraft(SignalHeader header, long samples, SignalAnalysisOptions options, FrequencyDraftSettings settings,
        SignalImpactReview? review, IReadOnlyList<SignalTransferSpectrum> results)
    {
        ArgumentNullException.ThrowIfNull(header); ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(settings); ArgumentNullException.ThrowIfNull(results);
        options.Validate(samples, header.Channels.Count);
        if (options.Calibrations is null || settings.Reference < 0 || settings.Reference >= header.Channels.Count ||
            options.Calibrations.ForChannel(settings.Reference).Kind != SignalSensorKind.Force || settings.Responses is null ||
            settings.Responses.Count > 63 || settings.Responses.Distinct().Count() != settings.Responses.Count ||
            settings.Responses.Any(i => i < 0 || i >= header.Channels.Count || i == settings.Reference || options.Calibrations.ForChannel(i).Kind != SignalSensorKind.Acceleration) ||
            settings.Curve is < 0 or > 3 || settings.ResultIndex < 0 || settings.ImpactIndex < -1 || settings.ImpactResponseIndex < 0 ||
            settings.Tab is < 0 or > 3 || settings.ImpactTab is < 0 or > 2 || settings.ChartTab is < 0 or > 3 || results.Count > 63 || results.Any(r => r is null))
            throw new ArgumentException("频响草稿的通道或显示设置无效。");
        foreach (var text in new[] { settings.Threshold, settings.PreTrigger, settings.TailLimit, settings.PreLimit, settings.MinimumHz, settings.MaximumHz })
            if (text is null || text.Length > 128 || text.Any(char.IsControl)) throw new ArgumentException("频响草稿参数文本无效。");
        if (settings.RejectReason is null || settings.RejectReason.Length > 500) throw new ArgumentException("频响草稿排除原因过长。");
        settings.H1View?.Validate(); settings.CoherenceView?.Validate();
        var analysis = settings.Impact ? options with { Channel = settings.Reference, Window = SignalWindow.Rectangular, OverlapPercent = 0, RemoveMean = true }
            : options with { Channel = settings.Reference };
        if (review is not null)
        {
            review.Validate(analysis, header.Channels.Count);
            var culture = CultureInfo.InvariantCulture;
            if (!settings.Impact || !settings.Responses.SequenceEqual(review.Responses) ||
                !double.TryParse(settings.Threshold, NumberStyles.Float, culture, out var threshold) || threshold != review.Settings.TriggerNewtons ||
                !int.TryParse(settings.PreTrigger, NumberStyles.Integer, culture, out var pre) || pre != review.Settings.PreTriggerSamples ||
                !double.TryParse(settings.TailLimit, NumberStyles.Float, culture, out var tail) || tail != review.Settings.TailRatioLimit ||
                !double.TryParse(settings.PreLimit, NumberStyles.Float, culture, out var limit) || limit != review.Settings.PreTriggerRatioLimit)
                throw new ArgumentException("敲击草稿参数与复核决定不一致。");
        }
        if (results.Count > 0)
        {
            if (!settings.Responses.SequenceEqual(results.Select(r => r.Source.ResponseChannel)) || settings.Impact != (review is not null))
                throw new ArgumentException("频响草稿结果与响应或分析方式不一致。");
            foreach (var result in results)
                if (result.Source.Footer.SampleCount != samples || JsonSerializer.Serialize(result.Source.Header) != JsonSerializer.Serialize(header) ||
                    JsonSerializer.Serialize(result.Source.Options) != JsonSerializer.Serialize(analysis) ||
                    JsonSerializer.Serialize(result.Source.Impacts) != JsonSerializer.Serialize(review))
                    throw new ArgumentException("频响草稿结果与原始记录或处理设置不一致。");
        }
        Header = header; Samples = samples; Options = options;
        Settings = settings with { Responses = Array.AsReadOnly(settings.Responses.ToArray()) };
        Review = review; Results = Array.AsReadOnly(results.ToArray());
    }
    public SignalHeader Header { get; }
    public long Samples { get; }
    public SignalAnalysisOptions Options { get; }
    public FrequencyDraftSettings Settings { get; }
    public SignalImpactReview? Review { get; }
    public IReadOnlyList<SignalTransferSpectrum> Results { get; }
}

public sealed class ProjectWorkbenchState
{
    public ProjectWorkbenchState(bool modalWorkflow, int page, int frequencySource, Guid? frequencyRecordId,
        IReadOnlyList<FrequencyAnalysisDraft> frequencyDrafts, IReadOnlyList<SignalPlotState> signalViews, SignalBackgroundState? background = null,
        LiveImpactCaptureDraft? liveImpact = null, int? commonMethod = null, IReadOnlyList<SingleAnalysisNavigation>? singleAnalysis = null)
    {
        if (commonMethod is < 0 or > 2 || page is < 0 or > 10 || frequencySource is < 0 or > 3 || frequencyDrafts is null || signalViews is null ||
            frequencyDrafts.Count > ProjectSignals.MaximumRecords || signalViews.Count > ProjectSignals.MaximumRecords ||
            frequencyDrafts.Any(d => d is null) || signalViews.Any(v => v is null) ||
            frequencyDrafts.Select(d => d.Header.Id).Distinct().Count() != frequencyDrafts.Count ||
            signalViews.Select(v => v.RecordId).Distinct().Count() != signalViews.Count ||
            frequencyRecordId is { } id && !frequencyDrafts.Any(d => d.Header.Id == id))
            throw new ArgumentException("工程工作位置或频响草稿清单无效。");
        foreach (var view in signalViews) { view.Time?.Validate(); view.Spectrum?.Validate(); }
        ModalWorkflow = modalWorkflow; Page = page; FrequencySource = frequencySource; FrequencyRecordId = frequencyRecordId;
        FrequencyDrafts = Array.AsReadOnly(frequencyDrafts.ToArray()); SignalViews = Array.AsReadOnly(signalViews.ToArray());
        Background = background;
        liveImpact?.Validate(); LiveImpact = liveImpact;
        CommonMethod = commonMethod;
        var navigation = singleAnalysis?.ToArray() ?? [];
        if (navigation.Length > ModalProject.MaximumMeasurements || navigation.Any(n => n is null) ||
            navigation.Select(n => n.MeasurementId).Distinct().Count() != navigation.Length)
            throw new ArgumentException("单条模态分析的查看清单无效。");
        foreach (var item in navigation) item.Validate();
        SingleAnalysis = Array.AsReadOnly(navigation);
    }
    public IReadOnlyList<SingleAnalysisNavigation> SingleAnalysis { get; }
    public int? CommonMethod { get; }
    public bool ModalWorkflow { get; }
    public int Page { get; }
    public int FrequencySource { get; }
    public Guid? FrequencyRecordId { get; }
    public IReadOnlyList<FrequencyAnalysisDraft> FrequencyDrafts { get; }
    public IReadOnlyList<SignalPlotState> SignalViews { get; }
    public SignalBackgroundState? Background { get; }
    public LiveImpactCaptureDraft? LiveImpact { get; }
    public void Validate(ProjectSignals? signals)
    {
        Background?.Validate(signals);
        foreach (var draft in FrequencyDrafts)
        {
            var record = signals?.Records.SingleOrDefault(r => r.Record.Id == draft.Header.Id)?.Record;
            if (record is null || record.Samples != draft.Samples || record.RateHz != draft.Header.ActualRateHz ||
                record.StartedUtc != draft.Header.StartedUtc || record.Origin != draft.Header.Origin || record.Draft.Inputs().Count != draft.Header.Channels.Count)
                throw new ArgumentException("频响草稿缺少匹配的工程原始记录。");
        }
        if (SignalViews.Any(v => signals?.Records.Any(r => r.Record.Id == v.RecordId) != true))
            throw new ArgumentException("图表工作位置缺少对应的原始记录。");
    }
}
