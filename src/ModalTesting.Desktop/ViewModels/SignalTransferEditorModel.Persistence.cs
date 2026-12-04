using ModalTesting.Core.Signals;
using OxyPlot;
using OxyPlot.Axes;

namespace ModalTesting.Desktop.ViewModels;

internal static class PlotViewMemory
{
    public static PlotViewRange? Capture(PlotModel? plot)
    {
        var x = plot?.Axes.FirstOrDefault(a => a.Position == AxisPosition.Bottom);
        var y = plot?.Axes.FirstOrDefault(a => a.Position == AxisPosition.Left);
        if (x is null || y is null) return null;
        var range = new PlotViewRange(x.ActualMinimum, x.ActualMaximum, y.ActualMinimum, y.ActualMaximum);
        try { range.Validate(); return range; } catch (ArgumentException) { return null; }
    }
    public static void Restore(PlotModel? plot, PlotViewRange? range)
    {
        if (range is null || plot is null) return;
        plot.Axes.FirstOrDefault(a => a.Position == AxisPosition.Bottom)?.Zoom(range.MinimumX, range.MaximumX);
        plot.Axes.FirstOrDefault(a => a.Position == AxisPosition.Left)?.Zoom(range.MinimumY, range.MaximumY);
        plot.InvalidatePlot(false);
    }
}

public sealed partial class SignalTransferEditorModel
{
    public event Action? DraftChanged;
    private int tabIndex, impactTabIndex, chartTabIndex;
    public int TabIndex { get => tabIndex; set { if (value is < 0 or > 3 || value == tabIndex) return; tabIndex = value; Notify(); TouchDraft(); } }
    public int ImpactTabIndex { get => impactTabIndex; set { if (value is < 0 or > 2 || value == impactTabIndex) return; impactTabIndex = value; Notify(); TouchDraft(); } }
    public int ChartTabIndex { get => chartTabIndex; set { if (value is < 0 or > 3 || value == chartTabIndex) return; chartTabIndex = value; Notify(); TouchDraft(); } }
    public string PersistenceSummary => Owner.FrequencyPersistenceSummary(this);
    public string PairingSummary => ReferenceIndex < 0 ? "请先设置力参考通道。" :
        "参考：" + Describe(ReferenceIndex) + " → 响应：" + string.Join("；", Responses.Where(r => r.Included).Select(r => Describe(r.Index)));
    private string Describe(int index)
    {
        var setup = Setup(index);
        var direction = Owner.MeasurementDirections.FirstOrDefault(d => d.Kind == setup?.Direction)?.Label ?? "未设置";
        return $"{Header.Channels[index].Name} ({Header.Channels[index].PhysicalChannel}) · 测点 {(string.IsNullOrWhiteSpace(setup?.Point) ? "未设置" : setup.Point)} · {direction}";
    }
    public bool IsAddedToProject => Owner.IsFrequencyDraftAdded(this);
    internal void RefreshAccess() { Refresh(); Notify(nameof(PersistenceSummary)); Notify(nameof(IsAddedToProject)); }
    private void TouchDraft() { if (!IsSaved) DraftChanged?.Invoke(); Notify(nameof(PairingSummary)); Notify(nameof(PersistenceSummary)); }
    public void NotifyPlotViewChanged() { if (!Owner.IsBusy) TouchDraft(); }
    public FrequencyAnalysisDraft CaptureDraft(long samples) => new(Header, samples, Options,
        new(ReferenceIndex, Responses.Where(r => r.Included).Select(r => r.Index).ToArray(), IsImpact,
            ImpactThreshold, ImpactPreTrigger, ImpactTail, ImpactPreLimit, MinimumHz, MaximumHz, RejectReason,
            Curve, ResultIndex, ImpactIndex, ImpactResponseIndex, TabIndex, ImpactTabIndex, ChartTabIndex,
            PlotViewMemory.Capture(H1Plot), PlotViewMemory.Capture(CoherencePlot)), ImpactReview, Results);

    public static SignalTransferEditorModel RestoreDraft(MainWindowViewModel owner, FrequencyAnalysisDraft draft)
    {
        var s = draft.Settings; var editor = new SignalTransferEditorModel(owner, draft.Header, draft.Options);
        editor.referenceIndex = s.Reference;
        foreach (var response in editor.Responses) response.Included = s.Responses.Contains(response.Index);
        editor.analysisMode = s.Impact ? 1 : 0;
        editor.impactThreshold = s.Threshold; editor.impactPreTrigger = s.PreTrigger; editor.impactTail = s.TailLimit; editor.impactPreLimit = s.PreLimit;
        editor.ImpactReview = draft.Review; editor.impactIndex = Math.Clamp(s.ImpactIndex, -1, (draft.Review?.Candidates.Count ?? 0) - 1);
        editor.impactResponseIndex = s.ImpactResponseIndex; editor.RebuildImpactRows();
        editor.Results = draft.Results; editor.resultIndex = Math.Clamp(s.ResultIndex, 0, Math.Max(0, draft.Results.Count - 1)); editor.curve = s.Curve;
        editor.minimum = s.MinimumHz; editor.maximum = s.MaximumHz; editor.rejectReason = s.RejectReason;
        editor.tabIndex = s.Tab >= 2 && draft.Results.Count == 0 || s.Tab == 1 && !s.Impact ? 0 : s.Tab;
        // The waveform itself is read on demand; retain the user's page and show its read prompt.
        editor.impactTabIndex = s.ImpactTab; editor.chartTabIndex = s.ChartTab;
        editor.Message = "已恢复本记录的频响草稿、复核决定和计算结果。";
        editor.Draw(); PlotViewMemory.Restore(editor.H1Plot, s.H1View); PlotViewMemory.Restore(editor.CoherencePlot, s.CoherenceView);
        return editor;
    }
}
