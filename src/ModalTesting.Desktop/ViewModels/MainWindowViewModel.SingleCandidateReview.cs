using System.Numerics;
using ModalTesting.Core.Models;
using ModalTesting.Numerics.ModalFitting;
using OxyPlot;
using OxyPlot.Axes;
using OxyPlot.Legends;
using OxyPlot.Series;

namespace ModalTesting.Desktop.ViewModels;
public sealed partial class MainWindowViewModel
{
    private bool singleCandidateNoiseConfirmed, singleCandidateAllOrders;
    private string singleCandidateFilter = "全部";
    public bool SingleCandidateNoiseConfirmed
    {
        get => singleCandidateNoiseConfirmed;
        set { if (!IsBusy && Set(ref singleCandidateNoiseConfirmed, value)) { NotifySingleCandidateList(); NotifySingleDiagnostics(); } }
    }
    public bool SingleCandidateAllOrders
    {
        get => singleCandidateAllOrders;
        set { if (!IsBusy && Set(ref singleCandidateAllOrders, value)) NotifySingleCandidateList(); }
    }
    public IReadOnlyList<string> SingleCandidateFilters { get; } = ["全部", "满足推荐", "待复核", "不推荐"];
    public string SingleCandidateFilter
    {
        get => singleCandidateFilter;
        set { if (!IsBusy && SingleCandidateFilters.Contains(value) && Set(ref singleCandidateFilter, value)) NotifySingleCandidateList(); }
    }
    public IReadOnlyList<AdvancedPoleRow> FilteredSingleCandidateRows
    {
        get
        {
            var rows = AdvancedRows.Where(r => singleCandidateFilter == "全部" || r.SingleState == singleCandidateFilter || r.Included || ReferenceEquals(r, advancedCandidate)).ToArray();
            if (singleCandidateAllOrders) return rows;
            return rows.GroupBy(r => r.ChainKey).SelectMany(g =>
            {
                var retained = g.Where(r => r.Included || ReferenceEquals(r, advancedCandidate)).ToArray();
                return retained.Length > 0 ? retained : [g.OrderByDescending(r => r.SingleReview?.Status == SharedCandidateStatus.Recommended)
                    .ThenByDescending(r => r.SingleReview?.RecommendationConsecutive ?? 0).ThenByDescending(r => r.Pole.Consecutive).ThenByDescending(r => r.Pole.Order).First()];
            }).OrderBy(r => r.Pole.FrequencyHz).ThenBy(r => r.Pole.Order).ToArray();
        }
    }
    public string SingleCandidateFilterSummary => $"显示 {FilteredSingleCandidateRows.Count} 行（含勾选/焦点） · {AdvancedRows.Select(r=>r.ChainKey).Distinct().Count()} 链 / {AdvancedRows.Count} 候选";
    public bool SingleCandidatePolicyPending => AdvancedModal?.CandidateReview is { } r && r.Data.Options.NoiseAssumptionsConfirmed != singleCandidateNoiseConfirmed;
    public string SingleCandidatePolicySummary => AdvancedModal?.CandidateReview is not { } r
        ? "旧扫描保留跨阶稳定规则；点击重新评估，补齐候选质量依据。"
        : $"当前采用：{CandidatePolicyNames.Applied(r.Data.Options.NoiseAssumptionsConfirmed)}；" +
          (SingleCandidatePolicyPending ? "条件已修改，待重新评估；表格及勾选建议仍使用上次规则。" : "候选推荐与已提交重构分别保留。") +
          (SingleScanPending ? " 扫描参数有草稿；本次评估仍对应保存的扫描，请先重新扫描。" : "");
    public string SingleSuggestLabel => AdvancedModal?.CandidateReview is null ? "勾选跨阶稳定候选" : "勾选满足推荐的候选";
    public string SingleCandidateOverview => advancedCandidate is not { } r ? "选择候选查看质量依据。" :
        $"{r.Pole.FrequencyHz:G7} Hz · 当前判断：{r.SingleState} · 本链 {r.ChainSize} 个阶次候选\n" +
        (AdvancedModal?.CandidateReview is { } review ? $"采用{CandidatePolicyNames.Applied(review.Data.Options.NoiseAssumptionsConfirmed)}。" : "旧扫描尚未评估质量判据。") +
        (SingleCandidatePolicyPending ? "设置有待评估修改；这里仍显示上次评估的判断。" : "");
    public string SingleCandidateDetail { get; private set; } = "选择候选查看完整依据。";
    public PlotModel? SingleCandidateLocalPlot { get; private set; }
    public RelayCommand ReviewSingleCandidatesCommand { get; private set; } = null!;
    private void InitializeSingleCandidateReview() => ReviewSingleCandidatesCommand = new(() => _ = ReviewSingleCandidatesAsync(), () => !IsBusy && HasAdvancedScan && !SingleScanPending);
    public async Task ReviewSingleCandidatesAsync(CancellationToken token = default)
    {
        if (IsBusy || !HasAdvancedScan || SingleScanPending || AdvancedModal is not { } scan) return;
        var included = AdvancedRows.Where(r=>r.Included).Select(r=>r.Pole.Key).ToHashSet(); var focus = advancedCandidate?.Pole.Key;
        var options = new SingleCandidateReviewOptions(NoiseAssumptionsConfirmed: singleCandidateNoiseConfirmed); var transfer = CurrentSignalTransfer;
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(token); advancedCancellation = cancel;
        try
        {
            IsBusy = true; ErrorMessage = ""; RefreshAdvancedCommands(); StatusText = "正在评估单响应候选，人工勾选和已提交结果保留…";
            var result = await Task.Run(() => AdvancedModalIdentifier.AssessSingleCandidates(scan, transfer, options, cancel.Token), cancel.Token);
            cancel.Token.ThrowIfCancellationRequested(); RestoreAdvanced(result);
            foreach (var row in AdvancedRows) row.Included = included.Contains(row.Pole.Key);
            advancedCandidate = AdvancedRows.FirstOrDefault(r=>r.Pole.Key==focus) ?? AdvancedRows.FirstOrDefault();
            Changed(nameof(AdvancedCandidate)); RefreshSingleCandidateDetail(); UpdatePoleHighlight(false); RefreshAnalysisState(); MarkProjectChanged();
            StatusText = "候选质量已更新；人工勾选、原重构和精修保留，Ctrl+S 保存。";
        }
        catch (OperationCanceledException) { StatusText = "已取消候选评估，原扫描和选择保持不变。"; }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or ArithmeticException) { ErrorMessage = "无法评估候选：" + e.Message; }
        finally { advancedCancellation = null; IsBusy = false; RefreshAdvancedCommands(); }
    }
    private void RestoreSingleCandidateReview()
    {
        singleCandidateNoiseConfirmed = AdvancedModal?.CandidateReview?.Data.Options.NoiseAssumptionsConfirmed ?? false;
        var byKey = AdvancedRows.ToDictionary(r=>r.Pole.Key);
        foreach (var row in AdvancedRows)
        {
            var root = row;
            while (root.Pole.PreviousIndex is { } p && byKey.TryGetValue($"{root.Pole.Order-2}:{p}", out var previous)) root = previous;
            row.ChainKey = root.Pole.Key;
        }
        foreach (var chain in AdvancedRows.GroupBy(r=>r.ChainKey)) foreach (var row in chain) row.ChainSize = chain.Count();
        Changed(nameof(SingleCandidateNoiseConfirmed)); RefreshSingleCandidateDetail(); NotifySingleCandidateList();
    }
    private void NotifySingleCandidateList()
    {
        NotifyCandidateGuidance();
        foreach (var name in new[] {nameof(FilteredSingleCandidateRows), nameof(SingleCandidateFilterSummary), nameof(SingleCandidatePolicySummary), nameof(SingleCandidatePolicyPending), nameof(SingleSuggestLabel), nameof(SingleCandidateOverview)}) Changed(name);
        ReviewSingleCandidatesCommand?.Refresh();
        NotifySingleChainCommands();
    }
    private void RefreshSingleCandidateDetail()
    {
        SingleCandidateLocalPlot = null; SingleCandidateDetail = "本候选暂无逐阶质量依据；旧扫描可主动重新评估。";
        if (AdvancedModal is { CandidateReview: { } review } scan && advancedCandidate is { SingleReview: { } evidence } row)
        {
            var p = row.Pole; var c = evidence.Response;
            string N(double? v) => v?.ToString("G5") ?? "不可用";
            SingleCandidateDetail = evidence.Reason + "。\n" + $"{row.Evidence}；推荐连续 {evidence.RecommendationConsecutive}/{scan.Options.StableTransitions} 次。\n" +
                $"本阶整段误差 {N(c?.OrderRelativeError*100)}%；局部误差 {N(c?.LocalRelativeError*100)}%。模态/噪声 {N(c?.ModalToNoiseRatio)}；残差/噪声 {N(c?.ResidualToNoiseRatio)}。\n" +
                $"局部 {evidence.MinimumHz:G6}—{evidence.MaximumHz:G6} Hz，共 {evidence.FrequencyRows} 点；带宽分辨率{(evidence.Resolved?"满足":"不足")}，两侧覆盖{(evidence.BandCovered?"完整":"不足")}。\n" +
                $"有效平均 {N(c?.EffectiveAverages)}；噪声标准差下限 {N(c?.NoiseFloor)} m/N；扫描段 {c?.ClampedPoints ?? 0} 点应用下限。{c?.NoiseUnavailable}\n" +
                "门槛：相邻两阶频率/阻尼同时稳定且连续满足要求；幅值支持 ≥ 本响应峰值的 0.01%；局部窗口 ±max(3fζ,4.5Δf)，至少 9 点、共振带宽 ≥2Δf、两侧完整覆盖。整段重构误差判据要求两阶整段误差 ≤5%；H1 局部噪声判据要求两阶模态/噪声 ≥5 且残差/噪声 ≤2.5，整体误差提示仍保留。\n" +
                "曲线是候选所在完整阶次的估计，不是已提交重构。单响应不提供跨响应 MAC；噪声线不是置信区间，满足推荐不证明真实模态。";
            var estimate = review.Data.Estimates.Single(e=>e.Order==p.Order);
            if (estimate.Failure is null)
            {
                var fit = new AdvancedModalResult(scan.Input, scan.Options, scan.Orders, estimate.Residues, estimate.UpperResidual, estimate.LowerResidual);
                var residue = estimate.Residues.Single(r=>r.PoleKey==p.Key); var r = new Complex(residue.Real,residue.Imaginary);
                var plot = new PlotModel {Title=$"候选 {p.FrequencyHz:G6} Hz · 阶次 {p.Order}",TitleFontSize=13,DefaultFont="Microsoft YaHei UI",Background=OxyColors.White};
                plot.Axes.Add(new LinearAxis {Position=AxisPosition.Bottom,Title="频率 (Hz)",Minimum=evidence.MinimumHz,Maximum=evidence.MaximumHz});
                plot.Axes.Add(new LogarithmicAxis {Position=AxisPosition.Left,Title="m/N",StringFormat="G3"});
                plot.Legends.Add(new Legend {LegendPosition=LegendPosition.TopCenter,LegendPlacement=LegendPlacement.Outside,LegendOrientation=LegendOrientation.Horizontal,LegendFontSize=10});
                void Add(string title,string color,LineStyle style,Func<int,double?> value)
                {
                    var line = new LineSeries {Title=title,Color=OxyColor.Parse(color),LineStyle=style};
                    for(var k=0;k<scan.Band.Count;k++) if(scan.Band[k].FrequencyHz>=evidence.MinimumHz && scan.Band[k].FrequencyHz<=evidence.MaximumHz)
                    {var v=value(k);line.Points.Add(v is >0 && double.IsFinite(v.Value)?new(scan.Band[k].FrequencyHz,v.Value):DataPoint.Undefined);}
                    plot.Series.Add(line);
                }
                Add("输入","#2458A6",LineStyle.Solid,k=>scan.Band[k].Magnitude);
                Add("本阶重构","#B76816",LineStyle.Dash,k=>fit.Samples[k].Magnitude);
                Add("候选分量","#7651A6",LineStyle.DashDot,k=>{var s=new Complex(0,2*Math.PI*scan.Band[k].FrequencyHz);return(r/(s-p.Pole)+Complex.Conjugate(r)/(s-Complex.Conjugate(p.Pole))).Magnitude;});
                Add("残差","#A52A2A",LineStyle.Solid,k=>fit.ResidualSamples[k].Magnitude);
                if(review.Noise.Values is { } noise) Add("估计噪声","#276B48",LineStyle.Dot,k=>noise[k]);
                SingleCandidateLocalPlot=plot;
            }
        }
        Changed(nameof(SingleCandidateDetail)); Changed(nameof(SingleCandidateLocalPlot)); NotifySingleCandidateList();
        RefreshSingleChain();
    }
}
