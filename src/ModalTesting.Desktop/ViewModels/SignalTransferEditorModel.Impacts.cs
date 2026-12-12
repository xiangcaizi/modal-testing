using System.Globalization;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Signals;
using OxyPlot;
using OxyPlot.Annotations;
using OxyPlot.Axes;
using OxyPlot.Series;

namespace ModalTesting.Desktop.ViewModels;

public sealed record ImpactReviewRow(int Index, SignalImpactCandidate Candidate, double RateHz)
{
    public string Label => $"{Index + 1:00} · {Candidate.TriggerSample / RateHz:F4} s · " + (Candidate.Decision switch { ImpactDecision.Accepted => "已接受", ImpactDecision.Rejected => "已排除", _ => "待复核" });
    public string Quality => Candidate.Quality;
}

public sealed partial class SignalTransferEditorModel
{
    private int analysisMode, impactIndex = -1, impactResponseIndex;
    private string impactThreshold = "20", impactPreTrigger = "64", impactTail = "0.05", impactPreLimit = "0.05", rejectReason = "人工排除";
    public IReadOnlyList<string> AnalysisModes { get; } = ["连续 Welch 分段", "敲击识别与复核"];
    public int AnalysisMode { get => analysisMode; set { if (!CanEdit || value == analysisMode || value is < 0 or > 1) return; analysisMode = value; Notify(); Notify(nameof(IsImpact)); Notify(nameof(InputSummary)); Clear(); } }
    public bool IsImpact => analysisMode == 1;
    public bool CanInspectImpacts => !Busy;
    public SignalAnalysisOptions AnalysisOptions => IsImpact ? Options with { Channel = ReferenceIndex, Window = SignalWindow.Rectangular, OverlapPercent = 0, RemoveMean = true } : Options with { Channel = ReferenceIndex };
    public string ImpactThreshold { get => impactThreshold; set { if (!CanEdit || value == impactThreshold) return; impactThreshold = value; Notify(); Clear(); } }
    public string ImpactPreTrigger { get => impactPreTrigger; set { if (!CanEdit || value == impactPreTrigger) return; impactPreTrigger = value; Notify(); Clear(); } }
    public string ImpactTail { get => impactTail; set { if (!CanEdit || value == impactTail) return; impactTail = value; Notify(); Clear(); } }
    public string ImpactPreLimit { get => impactPreLimit; set { if (!CanEdit || value == impactPreLimit) return; impactPreLimit = value; Notify(); Clear(); } }
    public string RejectReason { get => rejectReason; set { if (value == rejectReason) return; rejectReason = value; Notify(); RefreshImpacts(); } }
    public SignalImpactSettings ImpactSettings() => new(ModalScanInput.Number(ImpactThreshold, "正向触发阈值 (N)"), ModalScanInput.Integer(ImpactPreTrigger, "预触发点数"),
        ModalScanInput.Number(ImpactTail, "尾部 RMS/峰值上限"), ModalScanInput.Number(ImpactPreLimit, "触发前 RMS/峰值上限"));
    public string ImpactError
    {
        get { if (!IsImpact) return ""; try { ImpactSettings().Validate(AnalysisOptions); return ""; } catch (Exception e) when (e is ArgumentException or FormatException or OverflowException) { return "请检查敲击参数：" + e.Message; } }
    }
    public SignalImpactReview? ImpactReview { get; private set; }
    public IReadOnlyList<ImpactReviewRow> ImpactRows { get; private set; } = [];
    public int ImpactIndex { get => impactIndex; set { if (Busy || value == impactIndex || value < 0 || value >= ImpactRows.Count) return; impactIndex = value; ImpactPlot = null; Notify(); Notify(nameof(ImpactPlot)); RefreshImpacts(); } }
    public SignalImpactCandidate? SelectedImpact => ImpactReview?.Candidates.ElementAtOrDefault(impactIndex);
    public bool CanDetectImpacts => CanEdit && Owner.CanUseFrequencyDraft(this) && IsImpact && ReferenceIndex >= 0 && Responses.Any(c => c.Included) && ImpactError.Length == 0;
    public bool CanAcceptCleanImpacts => CanEdit && ImpactReview?.Candidates.Any(c => c.CanAccept && c.Decision == ImpactDecision.Pending) == true;
    public bool CanAcceptImpact => CanEdit && SelectedImpact is { CanAccept: true, Decision: not ImpactDecision.Accepted };
    public bool CanRejectImpact => CanEdit && SelectedImpact is { } candidate && !string.IsNullOrWhiteSpace(RejectReason) && RejectReason.Length <= 500
        && (candidate.Decision != ImpactDecision.Rejected || candidate.Reason != RejectReason.Trim());
    public bool CanPreviewImpact => !Busy && SelectedImpact is { } c && !c.Flags.HasFlag(SignalImpactFlags.Incomplete) && Owner.CanPreviewSignalImpacts(this);
    public string ImpactSummary => ImpactReview is null ? "先识别候选；无异常的片段仍需接受后才参与 H1。" :
        $"候选 {ImpactRows.Count} 次 · 已接受 {ImpactReview.AcceptedCount} · 待复核 {ImpactReview.Candidates.Count(c => c.Decision == ImpactDecision.Pending)} · 已排除 {ImpactReview.Candidates.Count(c => c.Decision == ImpactDecision.Rejected)}";
    public string SelectedImpactSummary => SelectedImpact is not { } c ? "选择一个候选查看质量；查看波形需要打开对应的原始记录。" :
        $"{c.Quality}\n额外触发 {c.AdditionalTriggers} 次 · 最大尾部 RMS/峰值 {c.WorstTailRatio:P2} · 最大触发前 RMS/峰值 {c.WorstPreTriggerRatio:P2}\n" +
        (c.Decision == ImpactDecision.Rejected ? "排除原因：" + c.Reason : "质量比值取所选力和响应通道的最大值。") +
        (IsSaved ? "\n当前显示已保存的复核快照。" : "");
    public PlotModel? ImpactPlot { get; private set; }
    public bool HasImpactWaveform => ImpactPlot is not null;
    public void ResetImpactZoom()
    {
        if (ImpactPlot is not { } plot) return;
        plot.ResetAllAxes(); plot.InvalidatePlot(false);
    }
    public string ImpactWaveformContext => SelectedImpact is null ? "尚未选择敲击" :
        ImpactRows[impactIndex].Label + (ImpactReview is { } review && impactResponseIndex < review.Responses.Count
            ? " · 响应：" + Label(review.Responses[impactResponseIndex]) : "");
    public string ImpactWaveformHint => Busy ? "正在处理，请稍候。" : ImpactReview is null
        ? "先在“识别参数”中识别敲击，再选择候选查看波形。" : SelectedImpact is not { } candidate
        ? "在“候选复核”中选择一次敲击。" : candidate.Flags.HasFlag(SignalImpactFlags.Incomplete)
        ? "此候选片段不完整，无法读取完整波形；请调整分析时间段或分段点数后重新识别。"
        : !Owner.CanPreviewSignalImpacts(this) ? "请先在信号后处理中打开这次敲击对应的原始记录，再返回读取波形。"
        : "点击“读取波形”查看当前敲击与响应。";
    public IReadOnlyList<SignalChannelChoice> ImpactResponseChoices => ImpactReview?.Responses.Select((c, i) => new SignalChannelChoice(i, Header.Channels[c].Name)).ToArray() ?? [];
    public int ImpactResponseIndex { get => impactResponseIndex; set { if (Busy || value == impactResponseIndex || value < 0 || value >= (ImpactReview?.Responses.Count ?? 0)) return; impactResponseIndex = value; ImpactPlot = null; Notify(); Notify(nameof(ImpactPlot)); RefreshImpacts(); } }
    public void PublishImpacts(SignalImpactReview review)
    {
        ImpactPlot = null; Notify(nameof(ImpactPlot));
        ImpactReview = review; impactIndex = review.Candidates.Count > 0 ? 0 : -1; RebuildImpactRows();
        ClearResults(review.Candidates.Count == 0 ? "未找到正向越阈值敲击，请检查通道、阈值、极性和时间选区。" : "识别完成；复核候选后接受，再计算 H1。异常片段需调整时间段或参数后重新识别。");
    }
    public void RestoreImpacts(SignalImpactReview review)
    {
        analysisMode = 1; impactThreshold = review.Settings.TriggerNewtons.ToString("G17", CultureInfo.InvariantCulture);
        impactPreTrigger = review.Settings.PreTriggerSamples.ToString(CultureInfo.InvariantCulture); impactTail = review.Settings.TailRatioLimit.ToString("G17", CultureInfo.InvariantCulture);
        impactPreLimit = review.Settings.PreTriggerRatioLimit.ToString("G17", CultureInfo.InvariantCulture);
        ImpactReview = review; impactIndex = review.Candidates.Count > 0 ? 0 : -1; RebuildImpactRows();
        foreach (var name in new[] { nameof(AnalysisMode), nameof(IsImpact), nameof(InputSummary), nameof(ImpactThreshold), nameof(ImpactPreTrigger), nameof(ImpactTail), nameof(ImpactPreLimit) }) Notify(name);
        Refresh();
    }
    public void AcceptCleanImpacts()
    {
        if (!CanAcceptCleanImpacts) return;
        ChangeDecisions((c, _) => c.CanAccept && c.Decision == ImpactDecision.Pending ? c with { Decision = ImpactDecision.Accepted, Reason = "" } : c);
    }
    public void DecideImpact(bool accept)
    {
        if (accept ? !CanAcceptImpact : !CanRejectImpact) return;
        ChangeDecisions((c, i) => i == impactIndex ? c with { Decision = accept ? ImpactDecision.Accepted : ImpactDecision.Rejected, Reason = accept ? "" : RejectReason.Trim() } : c);
    }
    private void ChangeDecisions(Func<SignalImpactCandidate, int, SignalImpactCandidate> change)
    {
        var review = ImpactReview!; ImpactReview = new(review.Settings, review.Responses, review.Candidates.Select(change).ToArray());
        RebuildImpactRows(); ClearResults("复核决定已更新，请重新计算 H1。尚未加入工程。");
    }
    private void RebuildImpactRows()
    {
        ImpactRows = ImpactReview?.Candidates.Select((c, i) => new ImpactReviewRow(i, c, Header.ActualRateHz)).ToArray() ?? [];
        impactResponseIndex = Math.Clamp(impactResponseIndex, 0, Math.Max(0, (ImpactReview?.Responses.Count ?? 1) - 1));
        Notify(nameof(ImpactRows)); Notify(nameof(ImpactIndex)); Notify(nameof(ImpactResponseChoices)); Notify(nameof(ImpactResponseIndex)); RefreshImpacts();
    }
    private void ClearImpacts() { ImpactReview = null; impactIndex = -1; ImpactPlot = null; Notify(nameof(ImpactPlot)); RebuildImpactRows(); }
    private void RefreshImpacts()
    {
        foreach (var name in new[] { nameof(CanInspectImpacts), nameof(CanDetectImpacts), nameof(CanAcceptCleanImpacts), nameof(CanAcceptImpact), nameof(CanRejectImpact), nameof(CanPreviewImpact), nameof(ImpactError), nameof(ImpactSummary), nameof(SelectedImpactSummary), nameof(HasImpactWaveform), nameof(ImpactWaveformContext), nameof(ImpactWaveformHint) }) Notify(name);
    }
    public void PublishImpactWaveform(double[][] raw, IReadOnlyList<int> channels)
    {
        var plot = new PlotModel { Title = "敲击波形 · 相对触发时间", TitleFontSize = 13, DefaultFont = "Microsoft YaHei UI", DefaultFontSize = 11, Background = OxyColors.White };
        plot.Axes.Add(new ModalPlotAxis { Position = AxisPosition.Bottom, Title = "相对触发时间 (s)" });
        plot.Axes.Add(new ModalPlotAxis { Position = AxisPosition.Left, Title = "力 (N)", Key = "force", ClipTitle = false });
        plot.Axes.Add(new ModalPlotAxis { Position = AxisPosition.Right, Title = "响应 (m/s²)", Key = "response", ClipTitle = false });
        plot.Legends.Add(new OxyPlot.Legends.Legend { LegendPosition = OxyPlot.Legends.LegendPosition.TopRight });
        // One response at a time keeps the axes readable; all responses remain in the quality calculation.
        for (var c = 0; c < Math.Min(2, channels.Count); c++)
        {
            var calibration = Options.Calibrations!.ForChannel(channels[c]);
            if (calibration.Kind == SignalSensorKind.Acceleration) calibration = calibration with { OutputUnit = SignalOutputUnit.MetresPerSecondSquared };
            var scale = calibration.ScalePerVolt(); var series = new ViewportLineSeries { Title = Header.Channels[channels[c]].Name, YAxisKey = c == 0 ? "force" : "response", Color = c == 0 ? OxyColor.Parse("#2458A6") : OxyColor.Parse("#28755B") };
            SignalTimePlots.ConfigureTracker(series, c == 0 ? "N" : "m/s²", relativeToTrigger: true);
            var stride = Math.Max(1, raw[c].Length / 1000);
            for (var start = 0; start < raw[c].Length; start += stride)
            {
                var end = Math.Min(start + stride, raw[c].Length); var min = start; var max = start;
                for (var j = start + 1; j < end; j++) { if (raw[c][j] < raw[c][min]) min = j; if (raw[c][j] > raw[c][max]) max = j; }
                foreach (var j in new[] { min, max }.Distinct().Order()) series.Points.Add(new((j - ImpactReview!.Settings.PreTriggerSamples) / Header.ActualRateHz, raw[c][j] * scale));
            }
            plot.Series.Add(series);
        }
        plot.Annotations.Add(new LineAnnotation { Type = LineAnnotationType.Vertical, X = 0, Color = OxyColors.Gray, Text = "触发" });
        ImpactPlot = plot; Notify(nameof(ImpactPlot)); RefreshImpacts(); Message = "波形保留区间极值；蓝色为力（左轴），绿色为 " + Header.Channels[channels[1]].Name + "（右轴）。原始样本未简化。";
    }
}
