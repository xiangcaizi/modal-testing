using System.Numerics;
using ModalTesting.Core.Models;
using OxyPlot;
using OxyPlot.Axes;
using OxyPlot.Legends;
using OxyPlot.Series;

namespace ModalTesting.Desktop.ViewModels;

public sealed record CandidateCheckRow(string Check, string Value, string Status);

public sealed partial class MainWindowViewModel
{
    private bool showCandidateComponent;
    private CurveOption? candidateCurve;
    public bool ShowCandidateComponent { get => showCandidateComponent; set { if (Set(ref showCandidateComponent, value)) RefreshSingleCandidateDetail(); } }
    public CurveOption CandidateCurve { get => candidateCurve ?? Curves[0]; set { if (value is not null && Curves.Contains(value) && Set(ref candidateCurve, value)) RefreshSingleCandidateDetail(); } }
    public string CandidateTitle => AdvancedCandidate is not { } r ? "选择一个候选" : $"{r.Pole.FrequencyHz:G6} Hz · 阻尼 {r.Pole.DampingPercent:G4}% · 模型阶次 {r.Pole.Order}";
    public string CandidateVerdict => AdvancedCandidate?.SingleReview is { } e ? (e.Status switch
        { SharedCandidateStatus.Recommended => "满足推荐", SharedCandidateStatus.NeedsReview => "需要复核", _ => "暂不推荐" }) + " · " + SingleCandidateNextStep?.Reason
        : "尚未评估候选质量，可在识别详情中重新评估。";
    public string CandidateRule => AdvancedModal?.CandidateReview is { } r ? "当前判据：" + CandidatePolicyNames.Applied(r.Data.Options.NoiseAssumptionsConfirmed) +
        (SingleCandidatePolicyPending ? "（设置有修改，尚未重新评估）" : "") : "只有跨阶稳定信息";
    public string CandidatePreviewContext => AdvancedCandidate is { SingleReview: { } e } r
        ? $"{e.MinimumHz:G6}—{e.MaximumHz:G6} Hz · 模型阶次 {r.Pole.Order} 的完整拟合，供选择候选时查看。" : "尚无局部拟合依据。";
    public IReadOnlyList<CandidateCheckRow> CandidateChecks { get; private set; } = [];
    public PlotModel? CandidateDiagnosticPlot { get; private set; }
    public string CandidateNoiseStatus { get; private set; } = "未评估噪声。";
    public bool HasCandidatePreview => SingleCandidateLocalPlot is not null;

    private void RefreshCandidatePresentation()
    {
        SingleCandidateLocalPlot = null; CandidateDiagnosticPlot = null; CandidateChecks = [];
        SingleCandidateDetail = "旧扫描尚无逐阶拟合依据，可重新评估。";
        CandidateNoiseStatus = "未评估噪声。";
        if (AdvancedModal is { CandidateReview: { } review } scan && AdvancedCandidate is { SingleReview: { } e } row)
        {
            var p = row.Pole; var c = e.Response; var noiseRule = review.Data.Options.NoiseAssumptionsConfirmed;
            var estimate = review.Data.Estimates.Single(x => x.Order == p.Order);
            var residueForCheck = estimate.Residues.SingleOrDefault(r => r.PoleKey == p.Key);
            double? peakFraction = residueForCheck is { } rc ? new Complex(rc.Real, rc.Imaginary).Magnitude /
                scan.Band.Max(s => s.Magnitude) / (2 * Math.PI * p.FrequencyHz * p.DampingRatio) : null;
            var spacing = scan.Band.Zip(scan.Band.Skip(1), (a, b) => b.FrequencyHz - a.FrequencyHz).Max();
            static string Number(double? v, string unit = "") => v is { } n && double.IsFinite(n) ? $"{n:G5}{unit}" : "未提供";
            static string Checked(double? v, Func<double, bool> predicate) => v is null ? "未评估" : predicate(v.Value) ? "满足" : "未满足";
            var checks = new List<CandidateCheckRow>
            {
                new("跨阶频率变化", Number(p.FrequencyChange * 100, "%"), Checked(p.FrequencyChange, v => v <= scan.Options.FrequencyTolerance)),
                new("跨阶阻尼变化", Number(p.DampingChange * 100, "%"), Checked(p.DampingChange, v => v <= scan.Options.DampingTolerance)),
                new("连续通过", $"{e.RecommendationConsecutive} / {scan.Options.StableTransitions} 次", e.RecommendationConsecutive >= scan.Options.StableTransitions ? "满足" : "未满足"),
                new("候选幅值 / 响应峰值", Number(peakFraction * 100, "%"), c is null ? "未评估" : c.AmplitudeSupported ? "满足" : "未满足"),
                new("共振两侧覆盖", $"{e.MinimumHz:G5}—{e.MaximumHz:G5} Hz", c is null ? "未评估" : e.BandCovered ? "完整" : "不足"),
                new("局部频点与带宽分辨率", $"{e.FrequencyRows} 个频点；带宽 {2 * p.FrequencyHz * p.DampingRatio:G4} Hz；Δf {spacing:G4} Hz", c is null ? "未评估" : e.Resolved ? "满足" : "不足"),
                new("整段拟合误差", Number(c?.OrderRelativeError * 100, "%"), noiseRule ? "参考" : Checked(c?.OrderRelativeError, v => v <= SingleCandidateReview.MaximumRelativeError)),
                new("局部拟合误差", Number(c?.LocalRelativeError * 100, "%"), c is null ? "未评估" : "参考")
            };
            if (noiseRule)
            {
                checks.Add(new("候选贡献 / 噪声", Number(c?.ModalToNoiseRatio), Checked(c?.ModalToNoiseRatio, v => v >= SharedCandidateReview.MinimumModalToNoise)));
                checks.Add(new("残差 / 噪声", Number(c?.ResidualToNoiseRatio), Checked(c?.ResidualToNoiseRatio, v => v <= SharedCandidateReview.MaximumResidualToNoise)));
            }
            CandidateChecks = checks;
            CandidateNoiseStatus = review.Noise.Values is null || !string.IsNullOrEmpty(c?.NoiseUnavailable) ? "局部噪声依据不足：" + (c?.NoiseUnavailable ?? "当前输入没有可用的 H1 噪声依据。")
                : "噪声曲线是当前输入的估计标准差；残差与噪声均以幅值显示。";
            SingleCandidateDetail = $"频率容差 {scan.Options.FrequencyTolerance:P2}；阻尼容差 {scan.Options.DampingTolerance:P1}；连续通过 {scan.Options.StableTransitions} 次。\n" +
                $"幅值支持 ≥ 本响应峰值的 {SingleCandidateReview.MinimumPeakFraction:P2}；局部半宽 max(3fζ,4.5Δf)，至少 9 点，共振带宽 ≥2Δf，且两侧完整覆盖。\n" +
                (noiseRule ? "当前噪声判据：连续两阶候选贡献/噪声 ≥5，残差/噪声 ≤2.5；整段误差仅作参考。\n" : "当前整段误差判据：连续两阶整段拟合相对误差 ≤5%。\n") +
                $"有效平均 {Number(c?.EffectiveAverages)}；噪声标准差下限 {Number(c?.NoiseFloor, " m/N")}；{c?.ClampedPoints ?? 0} 个频点使用下限。\n" +
                "局部预览使用该阶模型的全部极点；候选贡献仅表示当前极点对的分量。单响应不提供跨响应 MAC，推荐不等于已确认真实模态。";
            if (estimate.Failure is null)
            {
                var fit = new AdvancedModalResult(scan.Input, scan.Options, scan.Orders, estimate.Residues, estimate.UpperResidual, estimate.LowerResidual);
                var residue = estimate.Residues.Single(r => r.PoleKey == p.Key); var r = new Complex(residue.Real, residue.Imaginary);
                PlotModel Plot(string title, bool logarithmic, string unit)
                {
                    var plot = new PlotModel { Title = title, TitleFontSize = 13, DefaultFont = "Microsoft YaHei UI", DefaultFontSize = 12, Background = OxyColors.White };
                    plot.Axes.Add(new ModalPlotAxis { Position = AxisPosition.Bottom, Title = "频率 (Hz)", Minimum = e.MinimumHz, Maximum = e.MaximumHz });
                    Axis axis = logarithmic ? new LogarithmicAxis() : new ModalPlotAxis();
                    axis.Position = AxisPosition.Left; axis.Title = unit; axis.StringFormat = "G4"; plot.Axes.Add(axis);
                    plot.Legends.Add(new Legend { LegendPosition = LegendPosition.TopCenter, LegendPlacement = LegendPlacement.Outside, LegendOrientation = LegendOrientation.Horizontal, LegendFontSize = 10 });
                    return plot;
                }
                void Add(PlotModel plot, string title, string color, LineStyle style, Func<int, double?> value, bool positive)
                {
                    var line = new ViewportLineSeries { Title = title, Color = OxyColor.Parse(color), LineStyle = style, StrokeThickness = 1.6 };
                    ModalResultPlots.ConfigureTracker(line, positive ? "幅值" : CandidateCurve.Label);
                    for (var k = 0; k < scan.Band.Count; k++) if (scan.Band[k].FrequencyHz >= e.MinimumHz && scan.Band[k].FrequencyHz <= e.MaximumHz)
                    { var v = value(k); line.Points.Add(v is { } n && double.IsFinite(n) && (!positive || n > 0) ? new(scan.Band[k].FrequencyHz, n) : DataPoint.Undefined); }
                    plot.Series.Add(line);
                }
                double? Project(Complex value) => CandidateCurve.Kind switch
                { CurveKind.Real => value.Real, CurveKind.Imaginary => value.Imaginary, CurveKind.Phase => value.Magnitude > 0 ? value.Phase * 180 / Math.PI : null, _ => value.Magnitude };
                var magnitude = CandidateCurve.Kind == CurveKind.Magnitude;
                var local = Plot("局部预览 · " + CandidateCurve.Label, magnitude, CandidateCurve.Kind == CurveKind.Phase ? "相位 (°)" : "m/N");
                Add(local, "实测频响", "#2458A6", LineStyle.Solid, k => Project(scan.Band[k].Value), magnitude);
                Add(local, "该阶模型拟合", "#B76816", LineStyle.Dash, k => Project(fit.Samples[k].Value), magnitude);
                if (ShowCandidateComponent) Add(local, "当前候选贡献", "#7651A6", LineStyle.DashDot, k =>
                { var s = new Complex(0, 2 * Math.PI * scan.Band[k].FrequencyHz); return Project(r / (s - p.Pole) + Complex.Conjugate(r) / (s - Complex.Conjugate(p.Pole))); }, magnitude);
                SingleCandidateLocalPlot = local;
                var diagnostic = Plot("局部残差与噪声 · 幅值", true, "m/N");
                Add(diagnostic, "该阶模型残差", "#A52A2A", LineStyle.Solid, k => fit.ResidualSamples[k].Magnitude, true);
                if (review.Noise.Values is { } noise) Add(diagnostic, "估计噪声", "#276B48", LineStyle.Dot, k => noise[k], true);
                CandidateDiagnosticPlot = diagnostic;
            }
        }
        foreach (var name in new[] { nameof(SingleCandidateDetail), nameof(SingleCandidateLocalPlot), nameof(CandidateTitle), nameof(CandidateVerdict), nameof(CandidateRule),
            nameof(CandidatePreviewContext), nameof(CandidateChecks), nameof(CandidateDiagnosticPlot), nameof(CandidateNoiseStatus), nameof(HasCandidatePreview) }) Changed(name);
        NotifySingleCandidateList(); RefreshSingleChain();
    }
}
