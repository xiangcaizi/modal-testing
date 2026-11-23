using System.Numerics;
using ModalTesting.Core.Models;
using OxyPlot;
using OxyPlot.Axes;
using OxyPlot.Legends;
using OxyPlot.Series;

namespace ModalTesting.Desktop.ViewModels;

public sealed record SharedCandidateChannelRow(SharedCandidateChannelEvidence Evidence)
{
    public string Name => Evidence.Name;
    public double OrderErrorPercent => 100 * Evidence.OrderRelativeError;
    public double LocalErrorPercent => 100 * Evidence.LocalRelativeError;
    public string ModalNoise => Evidence.ModalToNoiseRatio?.ToString("G5") ?? "不可用";
    public string ResidualNoise => Evidence.ResidualToNoiseRatio?.ToString("G5") ?? "不可用";
    public string Reason => Evidence.Reason;
}

public sealed partial class MainWindowViewModel
{
    private bool sharedCandidateNoiseConfirmed;
    private string sharedCandidateFilter = "全部";
    private bool sharedCandidateAllOrders;
    public bool SharedCandidateAllOrders
    {
        get=>sharedCandidateAllOrders;
        set { if(!IsBusy && Set(ref sharedCandidateAllOrders,value)) NotifySharedCandidateList(); }
    }
    private SharedCandidateChannelRow? sharedCandidateChannel;
    public bool SharedCandidateNoiseConfirmed { get => sharedCandidateNoiseConfirmed; set { if (!IsBusy) Set(ref sharedCandidateNoiseConfirmed, value); } }
    public IReadOnlyList<string> SharedCandidateFilters { get; } = ["全部", "满足推荐", "待复核", "不推荐"];
    public string SharedCandidateFilter
    {
        get => sharedCandidateFilter;
        set
        {
            if (IsBusy || !SharedCandidateFilters.Contains(value) || !Set(ref sharedCandidateFilter, value)) return;
            Changed(nameof(FilteredSharedAdvancedRows)); Changed(nameof(SharedCandidateFilterSummary));
            if (sharedCandidate is not null && FilteredSharedAdvancedRows.Contains(sharedCandidate)) return;
            sharedCandidate = FilteredSharedAdvancedRows.FirstOrDefault();
            Changed(nameof(SharedCandidate)); Changed(nameof(SharedCandidateDetail));
            RefreshSharedCandidateChannels(); UpdatePoleHighlight(true); FocusSharedPoleCommand?.Refresh();
            NotifySharedCandidateList();
        }
    }
    public IReadOnlyList<AdvancedPoleRow> FilteredSharedAdvancedRows
    {
        get
        {
            var filtered=SharedAdvancedRows.Where(r=>sharedCandidateFilter=="全部" || r.CombinedState==sharedCandidateFilter).ToArray();
            if(sharedCandidateAllOrders)return filtered;
            return filtered.GroupBy(r=>r.ChainKey).SelectMany(g=>g.Any(r=>r.Included) ? g.Where(r=>r.Included || ReferenceEquals(r,sharedCandidate)) :
                new[]{g.Contains(sharedCandidate) ? sharedCandidate! : g.OrderByDescending(r=>r.Review?.Status==SharedCandidateStatus.Recommended)
                    .ThenByDescending(r=>r.Review?.RecommendationConsecutive ?? r.Consistency?.Consecutive ?? 0).ThenByDescending(r=>r.Pole.Consecutive).ThenByDescending(r=>r.Pole.Order).First()})
                .OrderBy(r=>r.Pole.FrequencyHz).ThenBy(r=>r.Pole.Order).ToArray();
        }
    }
    public string SharedCandidateFilterSummary => $"显示 {FilteredSharedAdvancedRows.Count} 行 · 共 {SharedAdvancedRows.Select(r=>r.ChainKey).Distinct().Count()} 条匹配链 / {SharedAdvancedRows.Count} 个阶次候选；勾选保留。";
    public string SharedCandidateOverview => sharedCandidate is not { } r ? "选择候选查看原因与下一步。" :
        $"{r.Pole.FrequencyHz:G7} Hz · {r.CombinedState} · 本链 {r.ChainSize} 个阶次候选\n" +
        (AdvancedSharedModal?.Refinement?.Data.Poles.Any(p=>p.OriginalKey==r.Pole.Key)==true ? "该候选已有精修结果，可查看下方“精修后质量复核”。" :
         AdvancedSharedModal?.Scan.Selected.Any(p=>p.PoleKey==r.Pole.Key)==true ? "已提交重构，可查看残差并选择精修方式。" :
         r.Review?.Status==SharedCandidateStatus.Recommended ? "满足当前推荐条件；勾选并重构后，继续复核误差与噪声。" :
         "先查看逐响应依据与局部曲线，再决定是否手工勾选。") +
        (r.Review is { } e ? "\n主要依据："+e.Reason.Split('；')[0]+"。" : "\n旧扫描可主动重新评估以补齐局部依据。");
    public string SharedConsistencyOverview => AdvancedSharedModal?.Consistency is not { } c ? "尚无候选评估。" :
        c.Review is null ? "当前使用旧规则，原判断保持。可重新评估以查看新的局部依据。" :
        $"已应用：{CandidatePolicyNames.Applied(c.Review.Options.NoiseAssumptionsConfirmed)}；{SharedAdvancedRows.Where(r=>r.Review?.Status==SharedCandidateStatus.Recommended).Select(r=>r.ChainKey).Distinct().Count()} 条链含满足推荐的候选。详情和阈值可展开查看。";
    private void InitializeSharedCandidateChains()
    {
        var byKey=SharedAdvancedRows.ToDictionary(r=>r.Pole.Key);
        foreach(var row in SharedAdvancedRows)
        {
            var root=row;
            while(root.Pole.PreviousIndex is { } previous && byKey.TryGetValue($"{root.Pole.Order-2}:{previous}",out var prior))root=prior;
            row.ChainKey=root.Pole.Key;
        }
        foreach(var chain in SharedAdvancedRows.GroupBy(r=>r.ChainKey))foreach(var row in chain)row.ChainSize=chain.Count();
    }
    private void NotifySharedCandidateList()
    {
        Changed(nameof(FilteredSharedAdvancedRows));Changed(nameof(SharedCandidateFilterSummary));Changed(nameof(SharedCandidateAllOrders));
        Changed(nameof(SharedCandidateOverview));Changed(nameof(SharedConsistencyOverview));
        Changed(nameof(CanReviewCurrentSharedCandidate));
    }
    public string SharedCandidateLegend => "× 新极点　△ 仅频率稳定　● 频率与阻尼稳定　◇ " + (AdvancedSharedModal?.Consistency?.Review is null ? "旧规则通过" : "满足推荐") + "　□ 已勾选";
    public IReadOnlyList<SharedCandidateChannelRow> SharedCandidateChannels { get; private set; } = [];
    public SharedCandidateChannelRow? SharedCandidateChannel
    {
        get => sharedCandidateChannel;
        set { if (!IsBusy && value is not null && SharedCandidateChannels.Contains(value) && Set(ref sharedCandidateChannel, value)) RebuildCandidateLocalPlot(); }
    }
    public PlotModel? SharedCandidateLocalPlot { get; private set; }
    public string SharedCandidateChannelDetail => sharedCandidateChannel is not { } c ? "新扫描或重新评估后，选择候选可查看逐响应依据。" :
        $"{c.Name}：{c.Reason}。\n有效平均数 {c.Evidence.EffectiveAverages?.ToString("G6") ?? "不可用"}；噪声标准差下限 {c.Evidence.NoiseFloor?.ToString("G5") ?? "不可用"} m/N；扫描段内 {c.Evidence.ClampedPoints} 点应用下限。\n" +
        "曲线来自当前候选所在阶次的保存估计；完整阶次包含其他候选。噪声线为条件化标准差估计，不是置信区间；零幅值不画在对数轴上。";
    private static string DescribeCandidateReview(AdvancedPoleRow row, SharedCandidateEvidence e) =>
        $"{row.CombinedState} · 复 MAC {row.MacText} · 跨阶稳定连续 {e.StructuralConsecutive} 次 · 推荐连续 {e.RecommendationConsecutive} 次\n" +
        $"整体重构质量：{(e.OverallQualityPassed ? "通过" : "需复核")}；局部 {e.MinimumHz:G6}—{e.MaximumHz:G6} Hz，共 {e.FrequencyRows} 点；带宽分辨率{(e.Resolved ? "满足" : "不足")}，两侧覆盖{(e.BandCovered ? "完整" : "不足")}。\n{e.Reason}";
    private static string DescribeReviewSummary(SharedModalConsistency s)
    {
        var r = s.Review!;
        return $"满足推荐 {r.Evidence.Count(e => e.Status == SharedCandidateStatus.Recommended)} · 待复核 {r.Evidence.Count(e => e.Status == SharedCandidateStatus.NeedsReview)} · 不推荐 {r.Evidence.Count(e => e.Status == SharedCandidateStatus.NotRecommended)}（含不同阶次的同一稳定链）\n" +
            $"已应用：复 MAC ≥ {s.Options.MinimumMac:G4}，至少 2 个幅值支持响应，频率/阻尼/响应分布同时稳定，连续 {s.Input.Options.StableTransitions} 次。" +
            (r.Options.NoiseAssumptionsConfirmed ? $"H1 局部噪声判据已采用：相邻阶次至少 2 个相同响应的模态/噪声 RMS ≥ {SharedCandidateReview.MinimumModalToNoise}、残差/噪声 RMS ≤ {SharedCandidateReview.MaximumResidualToNoise}；整段误差超限保留为质量提示。" : $"整段重构误差判据：相邻两阶每条响应的整段误差均 ≤ {s.Options.MaximumRelativeError:P1}。噪声比仅供查看，未参与推荐。") +
            $"\n局部窗口 ±max(3fζ, 4.5Δf)，至少 9 点；共振带宽至少 2Δf，且两侧完整覆盖。整段质量上限 {s.Options.MaximumRelativeError:P1}。幅值支持：≥通道峰值的 0.01% 且 ≥最强均衡分量的 1%。这些工程门槛不代表物理真实性或统计置信度。";
    }
    private void RefreshSharedCandidateChannels()
    {
        var id = sharedCandidateChannel?.Evidence.MeasurementId;
        SharedCandidateChannels = sharedCandidate?.Review?.Channels.Select(c => new SharedCandidateChannelRow(c)).ToArray() ?? [];
        sharedCandidateChannel = SharedCandidateChannels.FirstOrDefault(c => c.Evidence.MeasurementId == id) ?? SharedCandidateChannels.FirstOrDefault();
        Changed(nameof(SharedCandidateChannels)); Changed(nameof(SharedCandidateChannel)); RebuildCandidateLocalPlot();
    }
    private void RebuildCandidateLocalPlot()
    {
        SharedCandidateLocalPlot = null;
        if (AdvancedSharedModal is { Consistency.Review: { } review } result && sharedCandidate is { Review: { } evidence } row && sharedCandidateChannel is { } channel)
        {
            var i = result.Input.Channels.ToList().FindIndex(c => c.Definition.Id == channel.Evidence.MeasurementId);
            var estimate = result.Consistency.Estimates.Single(e => e.Order == row.Pole.Order).Channels[i];
            var fit = new AdvancedModalResult(result.Input.Channels[i].Response, result.Input.Options, result.Scan.Orders, estimate.Residues, estimate.UpperResidual, estimate.LowerResidual);
            var residue = estimate.Residues.Single(r => r.PoleKey == row.Pole.Key); var r = new Complex(residue.Real, residue.Imaginary);
            var plot = new PlotModel { Title = $"{channel.Name} · 阶次 {row.Pole.Order} · {row.Pole.FrequencyHz:G6} Hz 候选", TitleFontSize = 13, DefaultFont = "Microsoft YaHei UI", Background = OxyColors.White };
            plot.Axes.Add(new LinearAxis { Position = AxisPosition.Bottom, Title = "频率 (Hz)", Minimum = evidence.MinimumHz, Maximum = evidence.MaximumHz });
            plot.Axes.Add(new LogarithmicAxis { Position = AxisPosition.Left, Title = "幅值 (m/N，对数)", StringFormat = "G3" });
            plot.Legends.Add(new Legend { LegendPosition = LegendPosition.TopCenter, LegendPlacement = LegendPlacement.Outside, LegendOrientation = LegendOrientation.Horizontal, LegendFontSize = 11 });
            void Add(string title, string color, Func<int, double?> value, LineStyle style = LineStyle.Solid)
            {
                var series = new LineSeries { Title = title, Color = OxyColor.Parse(color), LineStyle = style };
                for (var k = 0; k < fit.Band.Count; k++)
                    if (fit.Band[k].FrequencyHz >= evidence.MinimumHz && fit.Band[k].FrequencyHz <= evidence.MaximumHz)
                    { var y = value(k); series.Points.Add(y is > 0 && double.IsFinite(y.Value) ? new(fit.Band[k].FrequencyHz, y.Value) : DataPoint.Undefined); }
                plot.Series.Add(series);
            }
            Add("输入", "#2458A6", k => fit.Band[k].Magnitude);
            Add("完整阶次重构", "#B76816", k => fit.Samples[k].Magnitude, LineStyle.Dash);
            Add("候选分量", "#7651A6", k => { var s = new Complex(0, 2 * Math.PI * fit.Band[k].FrequencyHz); return (r / (s - row.Pole.Pole) + Complex.Conjugate(r) / (s - Complex.Conjugate(row.Pole.Pole))).Magnitude; });
            Add("复残差", "#A52A2A", k => fit.ResidualSamples[k].Magnitude);
            if (review.NoiseProfiles[i].Values is { } noise) Add("估计噪声标准差", "#276B48", k => noise[k], LineStyle.Dot);
            SharedCandidateLocalPlot = plot;
        }
        Changed(nameof(SharedCandidateLocalPlot)); Changed(nameof(SharedCandidateChannelDetail));
    }
}
