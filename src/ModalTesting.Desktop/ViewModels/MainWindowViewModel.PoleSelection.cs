using ModalTesting.Core.Models;
using OxyPlot;
using OxyPlot.Annotations;
using OxyPlot.Series;

namespace ModalTesting.Desktop.ViewModels;
public sealed partial class MainWindowViewModel
{
    private bool changingSingleSelection;
    private bool changingSharedSelection;
    private bool changingPolySelection;
    public string CandidateSelectionLabel => AdvancedCandidate is not { } row ? "尚未选择候选" :
        row.Included ? "已选入计算" : "未选入计算";
    public void ToggleSinglePole(string key)
    {
        if (IsBusy || !HasAdvancedScan) return;
        SelectPole(key, false);
        if (AdvancedCandidate is { } row && row.Pole.Key == key) row.Included = !row.Included;
    }
    public void ToggleSharedPole(string key)
    {
        if (IsBusy || AdvancedSharedModal is null) return;
        SelectPole(key, true);
        if (SharedCandidate is { } row && row.Pole.Key == key) row.Included = !row.Included;
    }
    public void TogglePolyreferencePole(string key)
    {
        if (IsBusy || Polyreference is null) return;
        SelectPolyreferencePole(key);
        if (PolyCandidate is { } row && row.Pole.Key == key) row.Included = !row.Included;
    }
    private void SinglePoleSelectionChanged(AdvancedPoleRow row)
    {
        if (changingSingleSelection) return;
        changingSingleSelection = true;
        try
        {
            ReplaceModalRepresentative(AdvancedRows, row);
        }
        finally { changingSingleSelection = false; }
    }
    private void SharedPoleSelectionChanged(AdvancedPoleRow row)
    {
        if (changingSharedSelection) return;
        changingSharedSelection = true;
        try { ReplaceModalRepresentative(SharedAdvancedRows, row); }
        finally { changingSharedSelection = false; }
    }
    private static void ReplaceModalRepresentative(IEnumerable<AdvancedPoleRow> rows, AdvancedPoleRow row) =>
        ModalCandidateSelection.ReplaceRepresentative(rows, row, r => r.Pole.Key,
            r => r.Pole.PreviousIndex is { } index ? $"{r.Pole.Order - 2}:{index}" : null,
            r => r.Included, (r, value) => r.Included = value);

    private void PolyPoleSelectionChanged(PolyreferenceCandidateRow row)
    {
        // Repeated roots have a group/subspace identity, not interchangeable individual vectors.
        if (changingPolySelection || row.Pole.RepeatedCluster) return;
        changingPolySelection = true;
        try
        {
            ModalCandidateSelection.ReplaceRepresentative(PolyCandidates.Where(r => !r.Pole.RepeatedCluster), row,
                r => r.Pole.Key, r => r.Pole.PreviousIndex is { } index ? $"{r.Pole.Degree - 2}:{index}" : null,
                r => r.Included, (r, value) => r.Included = value);
        }
        finally { changingPolySelection = false; }
    }
    private AdvancedPoleRow? advancedCandidate;
    public AdvancedPoleRow? AdvancedCandidate
    {
        get => advancedCandidate;
        set
        {
            if (IsBusy || value is null || !AdvancedRows.Contains(value) || !Set(ref advancedCandidate,value)) return;
            Changed(nameof(AdvancedCandidateDetail)); Changed(nameof(CandidateSelectionLabel)); RefreshSingleCandidateDetail(); UpdatePoleHighlight(false);
        }
    }
    public string AdvancedCandidateDetail => advancedCandidate is not { } r ? "点击极点选入或取消；选择表格行查看详情。" :
        $"{r.Pole.FrequencyHz:G7} Hz · 阶次 {r.Pole.Order} · {r.State}\n{r.Evidence}\n" +
        (AdvancedModal!.Selected.Any(p => p.PoleKey == r.Pole.Key) ? "该极点属于已提交重构；竖线标出其频率。" : "该极点尚未提交重构；当前重构曲线仍是上次结果。");

    public void SelectPole(string key, bool shared)
    {
        if (shared)
        {
            var row = SharedAdvancedRows.FirstOrDefault(r => r.Pole.Key == key);
            if (row is not null && !FilteredSharedAdvancedRows.Contains(row))
            { SharedCandidateFilter = "全部"; SharedCandidateAllOrders = true; }
            SharedCandidate = row;
        }
        else
        {
            var row = AdvancedRows.FirstOrDefault(r => r.Pole.Key == key);
            if (row is not null && !FilteredSingleCandidateRows.Contains(row)) { SingleCandidateFilter = "全部"; SingleCandidateAllOrders = true; }
            AdvancedCandidate = row;
        }
    }
    private void UpdatePoleHighlight(bool shared)
    {
        var scan = shared ? AdvancedSharedModal?.Scan : AdvancedModal;
        var candidate = shared ? sharedCandidate : advancedCandidate;
        var plot = shared ? SharedAdvancedStabilityPlot : AdvancedStabilityPlot;
        if (scan is null || plot is null) return;
        foreach (var old in plot.Series.Where(s => Equals(s.Tag,"candidate-chain")).ToArray()) plot.Series.Remove(old);
        if (candidate is { } row)
        {
            var keys = new HashSet<string> {row.Pole.Key}; var p = row.Pole;
            while (p.PreviousIndex is { } previous && scan.Poles.FirstOrDefault(x => x.Key == $"{p.Order-2}:{previous}") is { } parent)
            { keys.Add(parent.Key); p = parent; }
            foreach (var next in scan.Poles.OrderBy(p => p.Order))
                if (next.PreviousIndex is { } prior && keys.Contains($"{next.Order-2}:{prior}")) keys.Add(next.Key);
            var line = new LineSeries { Title = ModalCandidateSelection.InspectedChainTitle, Tag = "candidate-chain", Color = OxyColor.Parse("#7549AC"), StrokeThickness = 2, MarkerType = MarkerType.Circle, MarkerSize = 5, MarkerFill = OxyColors.Transparent, MarkerStroke = OxyColor.Parse("#7549AC") };
            ModalCandidateSelection.ConfigureTracker(line);
            foreach (var pole in scan.Poles.Where(p => keys.Contains(p.Key)).OrderBy(p => p.Order)) line.Points.Add(new(pole.FrequencyHz,pole.Order));
            plot.Series.Add(line);
        }
        plot.InvalidatePlot(false);
        foreach (var curve in shared ? new[] {SharedAdvancedFitPlot,SharedAdvancedResidualPlot} : new[] {AnalysisResultPlot,AnalysisResidualPlot})
        {
            if (curve is null) continue;
            foreach (var old in curve.Annotations.Where(a => Equals(a.Tag,"candidate-frequency")).ToArray()) curve.Annotations.Remove(old);
            // Result charts identify the selected computed mode; candidate inspection stays in the stability view.
            if (shared && candidate is { } selectedRow) curve.Annotations.Add(new LineAnnotation { Tag = "candidate-frequency", Type = LineAnnotationType.Vertical, X = selectedRow.Pole.FrequencyHz,
                Color = OxyColor.Parse("#7549AC"), LineStyle = LineStyle.Dash });
            curve.InvalidatePlot(false);
        }
        if (shared) UpdateSharedCursor();
    }
}
