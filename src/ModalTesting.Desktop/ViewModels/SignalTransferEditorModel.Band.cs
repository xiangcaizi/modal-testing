using System.Globalization;
using ModalTesting.Core.Signals;
using OxyPlot;
using OxyPlot.Annotations;
using OxyPlot.Axes;

namespace ModalTesting.Desktop.ViewModels;
public sealed partial class SignalTransferEditorModel
{
    private bool selectBand;
    public string BandSelectionError { get; private set; } = "";
    private void SetBandSelectionError(string text)
    { if (BandSelectionError != text) { BandSelectionError = text; Notify(nameof(BandSelectionError)); } }
    private readonly FrequencyPlotViewport frequencyViewport = new();
    public bool SelectBand { get => selectBand; set { selectBand = value; Notify(); } }
    public bool CanSelectBand => CanEdit && HasResults;
    public bool CanFocusBand => TryFocusBand(out _, out _);
    public PlotModel? ForceSpectrumPlot { get; private set; }
    public PlotModel? ResponseSpectrumPlot { get; private set; }
    private IEnumerable<PlotModel> FrequencyPlots => new[] { H1Plot, CoherencePlot, ForceSpectrumPlot, ResponseSpectrumPlot }.OfType<PlotModel>();
    private (double Low, double High)? InitialBand()
    {
        if (Results.Count == 0) return null;
        var bestStart = 1; var bestCount = 0; var start = 1; var count = 0;
        for (var k = 1; k < Results[0].Bins.Count; k++)
        { if (Results.All(r=>r.Bins[k].H1 is not null)) { if(count==0) start=k; count++; } else count=0; if(count>bestCount) { bestStart=start; bestCount=count; } }
        return bestCount < 2 ? null : (Results[0].Bins[bestStart].FrequencyHz,Results[0].Bins[bestStart+bestCount-1].FrequencyHz);
    }
    public string BandState => IsSaved ? $"已归档实际频段：{MinimumHz}—{MaximumHz} Hz（只读）" :
        InitialBand() is not { } initial ? "没有共同连续候选频段，请检查各响应的力谱缺口。" :
        TryBand(out var low,out var high) && low==initial.Low && high==initial.High ? "初始候选频段（仅满足计算条件）" : "用户所选频段（仍需复核质量依据）";
    public string BandExplanation => "初始范围取所有响应共有的最长连续正频率区间，仅按 H1 数值可计算性选择；不代表激励充分、相干合格或模态可信。选择后结合力谱、响应谱、相干及重构残差复核。";
    public string BandEvidence
    {
        get
        {
            if (!TryBand(out var low,out var high) || !HasResults) return "填写有效起止频率后显示当前选段依据。";
            return string.Join("\n", Results.Select(r=>
            {
                var bins=r.Bins.Where(b=>b.FrequencyHz>=low&&b.FrequencyHz<=high).ToArray();
                var valid=bins.Where(b=>b.Coherence is not null).Select(b=>b.Coherence!.Value).Order().ToArray();
                var source=r.Source; var name=source.Header.Channels[source.ResponseChannel].Name;
                return $"{name}：{bins.Length} 点，H1 缺口 {bins.Count(b=>b.H1 is null)}，相干可用 {valid.Length}/{bins.Length}" +
                    (valid.Length>0 ? $"，最小 {valid[0]:G4} / 中位 {valid[valid.Length/2]:G4}" : "（不可用，未补零）") +
                    $"；疑似过载：力 {source.ReferenceOverloads} 点 / 响应 {source.ResponseOverloads} 点。";
            }));
        }
    }
    public string EvidenceSummary => SelectedResult is not { } r ? "尚无结果。" :
        (r.Source.Impacts is { } impact ? $"已接受敲击 {impact.AcceptedCount} 次 / 候选 {impact.Candidates.Count} 次" :
            $"Welch 平均 {r.Source.AverageCount} 段，重叠 {r.Source.Options.OverlapPercent}%（不等于独立敲击次数）") +
        $"；Δf = {Header.ActualRateHz / Options.SegmentLength:G6} Hz。\n力谱计算下限 = {r.Bins.Max(b=>b.Density.Force)*SignalTransferSpectrum.RelativeForceFloor:G6} N²/Hz（全谱峰值 −80 dB，仅防止除以近零）。\n" +
        (r.Source.Footer.Completion==SignalCompletion.Interrupted ? "来源记录中断；此结果仅包含已保存的连续数据。" : "来源记录正常结束。") +
        (r.Source.AverageCount<2 ? " " + r.Source.SingleAverageAdvice() : " 相干还要求力谱高于计算下限且响应自谱大于零。") +
        " 相干缺失不显示为 0；高相干也不能单独保证准确。";
    private bool TryBand(out double low,out double high)
    {
        var a=double.TryParse(MinimumHz,NumberStyles.Float,CultureInfo.InvariantCulture,out low);
        var b=double.TryParse(MaximumHz,NumberStyles.Float,CultureInfo.InvariantCulture,out high);
        return a&&b&&double.IsFinite(low)&&double.IsFinite(high)&&low>=0&&high>low;
    }
    public void SetBandFromPlot(double first,double second)
    {
        if (!CanSelectBand || !double.IsFinite(first) || !double.IsFinite(second)) return;
        var lower=Math.Min(first,second); var upper=Math.Max(first,second);
        var bins=Results[0].Bins.Where(b=>b.FrequencyHz>=lower&&b.FrequencyHz<=upper).ToArray();
        if (bins.Length<2) { SetBandSelectionError("频段未更改：请至少框选两个频点，或直接输入起止频率。"); return; }
        SetBandSelectionError("");
        minimum=bins[0].FrequencyHz.ToString("G17",CultureInfo.InvariantCulture); maximum=bins[^1].FrequencyHz.ToString("G17",CultureInfo.InvariantCulture);
        Notify(nameof(MinimumHz)); Notify(nameof(MaximumHz)); Refresh(); UpdateBandVisuals();
    }
    public void ResetInitialBand()
    {
        if (!CanSelectBand || InitialBand() is not { } b) return;
        SetBandSelectionError("");
        MinimumHz=b.Low.ToString("G17",CultureInfo.InvariantCulture); MaximumHz=b.High.ToString("G17",CultureInfo.InvariantCulture);
    }
    public void FocusBand()
    {
        if (!TryFocusBand(out var low,out var high)) return;
        H1Plot?.Axes[0].Zoom(low,high); H1Plot?.InvalidatePlot(false);
        FitSpectrumAxes(low,high);
        NotifyPlotViewChanged();
    }
    // Viewing may include H1 gaps or DC; archiving retains its stricter validity rules.
    private bool TryFocusBand(out double low, out double high) => TryBand(out low, out high)
        && SelectedResult is { } result && low >= result.Bins[0].FrequencyHz && high <= result.Bins[^1].FrequencyHz;
    public void ResetFrequencyZoom()
    { frequencyViewport.Reset(); NotifyPlotViewChanged(); }
    private void FitSpectrumAxes(double low,double high)
    {
        if(SelectedResult is not { } r) return;
        foreach(var plot in new[]{ForceSpectrumPlot,ResponseSpectrumPlot}.OfType<PlotModel>())
        {
            var force=ReferenceEquals(plot,ForceSpectrumPlot);
            var values=r.Bins.Where(b=>b.FrequencyHz>=low&&b.FrequencyHz<=high).Select(b=>force?b.Density.Force:b.Density.Response).Where(v=>v>0).ToList();
            if(force) { var floor=r.Bins.Max(b=>b.Density.Force)*SignalTransferSpectrum.RelativeForceFloor; if(floor>0) values.Add(floor); }
            if(values.Count==0) continue;
            var min=Math.Log10(values.Min()); var max=Math.Log10(values.Max()); var pad=Math.Max(.25,(max-min)*.07);
            var lower=Math.Max(double.Epsilon,Math.Pow(10,min-pad)); var upper=Math.Min(double.MaxValue,Math.Pow(10,max+pad));
            if(lower<upper) plot.Axes[1].Zoom(lower,upper); plot.InvalidatePlot(false);
        }
    }
    private void UpdateBandVisuals()
    {
        var valid=TryBand(out var low,out var high);
        foreach(var plot in FrequencyPlots)
        {
            foreach(var mark in plot.Annotations.Where(a=>Equals(a.Tag,"selected-band")).ToArray()) plot.Annotations.Remove(mark);
            if(valid) plot.Annotations.Add(new RectangleAnnotation { Tag="selected-band",MinimumX=low,MaximumX=high,Fill=OxyColor.FromAColor(30,OxyColor.Parse("#2458A6")),Layer=AnnotationLayer.BelowSeries });
            plot.InvalidatePlot(false);
        }
        foreach(var name in new[]{nameof(BandState),nameof(BandEvidence),nameof(EvidenceSummary),nameof(CanSelectBand),nameof(CanFocusBand)}) Notify(name);
    }
    private void LinkFrequencyAxes()
    {
        frequencyViewport.Attach(HasResults ? Results : null, FrequencyPlots, range =>
        {
            if (range is { } r) FitSpectrumAxes(r.Minimum, r.Maximum);
            else if (SelectedResult is { } result) FitSpectrumAxes(0, result.Bins[^1].FrequencyHz);
        });
        UpdateBandVisuals();
    }
}
