using System.Globalization;
using ModalTesting.Core.Models;
using ModalTesting.Numerics.ModalFitting;
using ModalTesting.Storage.Exports;
using OxyPlot;
using OxyPlot.Axes;
using OxyPlot.Legends;
using OxyPlot.Series;

namespace ModalTesting.Desktop.ViewModels;
public sealed partial class MainWindowViewModel
{
    private bool singleNoiseConfirmed;
    private string singleNoiseUnavailable = "先提交重构。";
    private RefinementReviewRow? singleReviewSelection;
    private bool showSingleRefinementComparison;
    public bool ShowSingleRefinementComparison { get => showSingleRefinementComparison; set { if (!IsBusy && Set(ref showSingleRefinementComparison, value)) RefreshAnalysisState(); } }
    public string SingleAdoptionStatus => AdvancedModal is not { } r ? "尚无计算结果。" :
        $"当前使用：{r.ResultOrigin}。" + (r.Refinement is not null && !r.CanAdoptRefinement ? "精修需复核。" : "");
    public string SingleAdoptionDetail => AdvancedModal?.Refinement is { } r ? string.Join("；",r.Review.Poles.Select(p=>p.Reason).Distinct()) : "尚未计算精修。";
    public string SingleRefinementState => AdvancedModal?.Refinement is null ? "未精修" :
        SingleScanPending || SingleSelectionPending ? "设置已修改，请重新计算" :
        AdvancedModal.CanAdoptRefinement ? "复数精修完成" : "复数精修完成 · 需复核，可保存导出";
    public string SingleRefinementBlocker => AdvancedModal is { Refinement: not null, CanAdoptRefinement: false } r
        ? string.Join("；", r.Refinement.Review.Poles.Where(p => p.Status == RefinementReviewStatus.NeedsReview)
            .SelectMany(p => p.Reason.Split('；')).Distinct().Take(3)) : "";
    public RelayCommand AdoptSingleRefinementCommand { get; private set; } = null!;
    public RelayCommand UseSingleReconstructionCommand { get; private set; } = null!;
    public bool SingleNoiseConfirmed { get => singleNoiseConfirmed; set { if (!IsBusy && Set(ref singleNoiseConfirmed, value)) RefreshSingleRefinementCommands(); } }
    public string SingleNoiseEvidence { get; private set; } = "先提交重构。";
    public bool HasSingleRefinement => HasAdvancedScan && AdvancedModal?.Refinement is not null;
    public bool SingleSelectionPending => AdvancedModal is { } r && !AdvancedRows.Where(p => p.Included).Select(p => p.Pole.Key).ToHashSet().SetEquals(r.Selected.Select(p => p.PoleKey));
    public bool SingleScanPending => AdvancedModal is { } r && (AdvancedIdentification.Method != r.Options.Method || !Same(AnalysisMinimum, r.Options.MinimumHz) || !Same(AnalysisMaximum, r.Options.MaximumHz) ||
        !Same(AdvancedLowOrder, r.Options.MinimumOrder) || !Same(AdvancedHighOrder, r.Options.MaximumOrder) || !Same(AdvancedFrequencyTolerance, r.Options.FrequencyTolerance * 100) || !Same(AdvancedDampingTolerance, r.Options.DampingTolerance * 100));
    private static bool Same(string value, double expected) => double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) && double.IsFinite(n) && Math.Abs(n - expected) <= 1e-10 * Math.Max(1, Math.Abs(expected));
    public string SingleWorkflowStatus => AdvancedModal is null ? "选择频段，开始识别。" :
        SingleScanPending ? "设置待重新扫描；下方仍是上次已计算结果。" : SingleSelectionPending ?
        (AdvancedModal.Selected.Count==0 ? $"已选择 {AdvancedRows.Count(r => r.Included)} 个候选，可以计算模态参数。" : "选择有修改，点击“计算所选模态”更新结果。") :
        AdvancedModal.Selected.Count == 0 ? (AdvancedModalIdentifier.Suggest(AdvancedModal).Count == 0 ? "未找到满足推荐条件的候选。可展开识别详情查看原因。" : "候选已就绪，选择后计算模态参数。") :
        AdvancedModal.ResultOrigin + $" · {AdvancedModal.Selected.Count} 个模态";
    public string SingleRefinementSummary => AdvancedModal?.Refinement is not { } r ?
        "先计算所选模态，再选择普通精修或 H1 加权精修。" :
        $"{(r.Data.Weighting == SharedRefinementWeighting.H1OutputNoise ? "H1 噪声加权" : "普通最小二乘")} · {r.Data.Iterations} 次迭代 · " +
        (r.Data.Stop switch { SharedRefinementStop.Converged => "满足数值停止条件", SharedRefinementStop.Boundary => "触及局部边界", SharedRefinementStop.NoProgress => "未找到进一步下降", _ => "达到迭代上限" }) +
        (r.Data.Algorithm == SharedModalRefinement.SingleExpandedAlgorithm ? " · 已扩大频率搜索范围" : "") +
        $"\n重构误差 {100 * AdvancedModal.RelativeError:G5}% → {100 * r.RelativeErrors[0]:G5}%。" +
        (r.Data.Weighting == SharedRefinementWeighting.H1OutputNoise ? $" 加权目标 {100 * r.BeforeWeightedError:G5}% → {100 * r.AfterWeightedError:G5}%。" : "");
    public IReadOnlyList<SharedRefinementRow> SingleRefinementRows => AdvancedModal?.Refinement is not { } r ? [] : r.Data.Poles.Select((p, i) =>
        new SharedRefinementRow(p.OriginalKey, AdvancedModal.SelectedPoles[i].FrequencyHz, p.FrequencyHz, 100 * AdvancedModal.SelectedPoles[i].DampingRatio, 100 * p.DampingRatio)).ToArray();
    public IReadOnlyList<RefinementReviewRow> SingleReviewRows { get; private set; } = [];
    public RefinementReviewRow? SingleReviewSelection
    {
        get => singleReviewSelection;
        set { if (!IsBusy && value is not null && SingleReviewRows.Contains(value) && Set(ref singleReviewSelection, value)) RefreshSingleReview(); }
    }
    public string SingleReviewSummary => singleReviewSelection is not {Evidence:{ } p} row ? "完成精修后查看同批数据复核。" : $"{row.Status}：{p.Reason}。\n局部误差 {100*p.Channels[0].BeforeLocalError:G5}% → {100*p.Channels[0].AfterLocalError:G5}%；详细门槛和噪声依据可展开。";
    public string SingleReviewDetail { get; private set; } = "完成精修后查看同批数据复核。";
    public PlotModel? SingleReviewPlot { get; private set; }
    public RelayCommand RefineSingleEqualCommand { get; private set; } = null!;
    public RelayCommand RefineSingleNoiseCommand { get; private set; } = null!;
    public RelayCommand ClearSingleRefinementCommand { get; private set; } = null!;
    public RelayCommand ExportSingleRefinementCommand { get; private set; } = null!;
    public RelayCommand CancelSingleAnalysisCommand { get; private set; } = null!;
    public string SingleFitRunBlocker => IsBusy?"正在计算，可取消。":SingleScanPending?"识别设置已修改，请重新扫描。":SingleSelectionPending?"模态选择已修改，请先计算所选模态。":!HasAdvancedReconstruction?"先选择并计算模态。":AdvancedModal!.Selected.Count>8?"精修支持 1—8 个模态，请调整选择。":"";
    private bool CanRefineSingle => !IsBusy && HasAdvancedReconstruction && AdvancedModal!.Selected.Count <= 8 && !SingleSelectionPending && !SingleScanPending;
    private void InitializeSingleRefinement()
    {
        InitializeRealModal();
        AdoptSingleRefinementCommand = new(() => SetSingleRefinementAdoption(true), () => CanChangeSingleAdoption && AdvancedModal is { RefinementAdopted: false, CanAdoptRefinement: true });
        UseSingleReconstructionCommand = new(() => SetSingleRefinementAdoption(false), () => CanChangeSingleAdoption && AdvancedModal?.RefinementAdopted == true);
        RefineSingleEqualCommand = new(() => _ = RefineSingleAsync(SharedRefinementWeighting.EqualChannel), () => CanRefineSingle);
        RefineSingleNoiseCommand = new(() => _ = RefineSingleAsync(SharedRefinementWeighting.H1OutputNoise), () => CanRefineSingle && SingleNoiseConfirmed && singleNoiseUnavailable.Length == 0);
        CancelSingleAnalysisCommand = new(CancelAdvanced, () => IsBusy && advancedCancellation is not null);
        ClearSingleRefinementCommand = new(() =>
        {
            var r = AdvancedModal!; RestoreAdvanced(new(r.Input, r.Options, r.Orders, r.Selected, r.UpperResidual, r.LowerResidual,
                transfer: CurrentSignalTransfer, candidateReview: r.CandidateReview?.Data, realModal: r.RealModal?.Data,
                currentResult: r.CurrentResult == SingleModalResultKind.RealModal ? SingleModalResultKind.RealModal : SingleModalResultKind.Original));
            RefreshAnalysisState(); MarkProjectChanged();
        }, () => !IsBusy && HasSingleRefinement && !SingleSelectionPending && !SingleScanPending);
        ExportSingleRefinementCommand = new(() =>
        {
            PrepareDynamicsExport(refined: true);
        }, () => !IsBusy && HasSingleRefinement);
    }
    private bool CanChangeSingleAdoption => !IsBusy && HasSingleRefinement && !SingleSelectionPending && !SingleScanPending;
    public bool SetSingleRefinementAdoption(bool adopted)
    {
        if (!CanChangeSingleAdoption || AdvancedModal is not { } r) return false;
        if (adopted && !r.CanAdoptRefinement) { ErrorMessage = r.RefinementAdoptionReason; return false; }
        if (adopted == r.RefinementAdopted) return true;
        var pendingCandidateNoise = singleCandidateNoiseConfirmed; var pendingRefinementNoise = singleNoiseConfirmed;
        RestoreAdvanced(r.WithRefinementAdoption(adopted, CurrentSignalTransfer));
        singleCandidateNoiseConfirmed = pendingCandidateNoise; singleNoiseConfirmed = pendingRefinementNoise;
        Changed(nameof(SingleCandidateNoiseConfirmed)); Changed(nameof(SingleNoiseConfirmed));
        RefreshAnalysisState(); MarkProjectChanged(); ErrorMessage = "";
        StatusText = adopted ? "已采用精修；默认图表与导出同步，Ctrl+S 保存。已有命名版本保持不变。" : "已恢复使用原重构；精修及复核依据保留。Ctrl+S 保存。";
        return true;
    }
    public async Task RefineSingleAsync(SharedRefinementWeighting weighting, CancellationToken token = default)
    {
        if (!CanRefineSingle || AdvancedModal is not { } baseline) return;
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(token); advancedCancellation = cancel;
        try
        {
            IsBusy = true; ErrorMessage = ""; RefreshSingleRefinementCommands();
            var transfer = CurrentSignalTransfer; var confirmed = SingleNoiseConfirmed;
            var progress = new Progress<int>(i => { if (ReferenceEquals(advancedCancellation, cancel)) StatusText = $"单响应参数精修：第 {i} 次迭代，可取消…"; });
            var result = await Task.Run(() => SharedModalRefiner.RefineSingle(baseline, transfer, weighting, confirmed, cancel.Token, progress), cancel.Token);
            cancel.Token.ThrowIfCancellationRequested(); RestoreAdvanced(result.WithCurrentResult(SingleModalResultKind.ComplexRefinement, transfer)); RefreshAnalysisState(); MarkProjectChanged();
            StatusText = SingleRefinementState; RequestSingleModalResults();
        }
        catch (OperationCanceledException) { StatusText = "已取消，原扫描、重构及已有精修保留。"; }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or ArithmeticException) { ErrorMessage = "无法精修：" + e.Message; }
        finally { advancedCancellation = null; IsBusy = false; RefreshAdvancedCommands(); }
    }
    private void RestoreSingleRefinement()
    {
        singleNoiseConfirmed = AdvancedModal?.Refinement?.Data.AssumptionsConfirmed ?? false;
        singleNoiseUnavailable = "先提交重构。"; SingleNoiseEvidence = singleNoiseUnavailable;
        if (AdvancedModal is { } r)
            try { SingleNoiseEvidence = new SharedRefinementWeights(new ModalRefinementInput(r, CurrentSignalTransfer), SharedRefinementWeighting.H1OutputNoise).Evidence; singleNoiseUnavailable = ""; }
            catch (ArgumentException e) { SingleNoiseEvidence = singleNoiseUnavailable = e.Message; }
        var key = singleReviewSelection?.Evidence.PoleKey;
        SingleReviewRows = AdvancedModal?.Refinement?.Review.Poles.Select(p => new RefinementReviewRow(p)).ToArray() ?? [];
        singleReviewSelection = SingleReviewRows.FirstOrDefault(p => p.Evidence.PoleKey == key) ?? SingleReviewRows.FirstOrDefault();
        foreach (var name in new[] { nameof(SingleNoiseConfirmed), nameof(SingleNoiseEvidence), nameof(SingleRefinementSummary), nameof(SingleRefinementRows), nameof(SingleReviewRows), nameof(SingleReviewSelection) }) Changed(name);
        RefreshSingleReview();
    }
    private void RefreshSingleRefinementCommands()
    {
        foreach (var name in new[] { nameof(HasSingleRefinement), nameof(SingleWorkflowStatus), nameof(SingleSelectionPending), nameof(SingleScanPending), nameof(SingleAdoptionStatus), nameof(SingleAdoptionDetail) }) Changed(name);
        Changed(nameof(SingleFitRunBlocker));
        Changed(nameof(SingleRefinementState)); Changed(nameof(SingleRefinementBlocker));
        Changed(nameof(CurrentModalParameterSummary));
        AdoptSingleRefinementCommand?.Refresh(); UseSingleReconstructionCommand?.Refresh();
        RefineSingleEqualCommand?.Refresh(); RefineSingleNoiseCommand?.Refresh(); ClearSingleRefinementCommand?.Refresh(); ExportSingleRefinementCommand?.Refresh(); CancelSingleAnalysisCommand?.Refresh();
        NotifySingleCandidateList();
        NotifySingleDiagnostics();
        NotifyRealModal();
        NotifySingleModalCurrent();
    }
    private void RefreshSingleReview()
    {
        SingleReviewPlot = null; SingleReviewDetail = "完成精修后查看同批数据复核。";
        if (AdvancedModal is { Refinement: { } r } baseline && singleReviewSelection is { Evidence: { } p } row)
        {
            var c = p.Channels[0]; var noise = r.Review.NoiseProfiles[0];
            string N(double? n) => n?.ToString("G5") ?? "不可用";
            SingleReviewDetail = $"{row.Status}：{p.Reason}。\n局部误差 {100*c.BeforeLocalError:G5}% → {100*c.AfterLocalError:G5}%；残差/噪声 {N(c.BeforeResidualToNoise)} → {N(c.AfterResidualToNoise)}。\n" +
                $"频率变化 {p.FrequencyChangePercent:G5}%；阻尼变化 {p.DampingChangePoints:G5} 个百分点。共同窗口 {p.MinimumHz:G6}—{p.MaximumHz:G6} Hz，{p.Rows} 点。\n" +
                $"模态/噪声 {N(c.BeforeModalToNoise)} → {N(c.AfterModalToNoise)}；估计有效平均 {N(noise.EffectiveAverages)}，标准差下限 {N(noise.Floor)} m/N，扫描段 {noise.ClampedPoints} 点受限。\n" +
                "门槛：整段误差 ≤5%，局部残差/噪声 ≤2.5，单响应模态/噪声 ≥5，至少 9 点且带宽 ≥2 个频率间隔；局部误差增加仍提示。仅同批数据拟合复核，不是独立验证或参数置信区间。";
            var plot = new PlotModel { Title = "单响应 · 局部残差（对数纵轴）", TitleFontSize = 13, DefaultFont = "Microsoft YaHei UI", Background = OxyColors.White };
            plot.Axes.Add(new LinearAxis { Position = AxisPosition.Bottom, Title = "频率 (Hz)", Minimum = p.MinimumHz, Maximum = p.MaximumHz });
            plot.Axes.Add(new LogarithmicAxis { Position = AxisPosition.Left, Title = "m/N", StringFormat = "G3" });
            plot.Legends.Add(new Legend { LegendPosition = LegendPosition.TopCenter, LegendPlacement = LegendPlacement.Outside, LegendOrientation = LegendOrientation.Horizontal, LegendFontSize = 10 });
            void Add(string title, string color, LineStyle style, Func<int, double?> value)
            {
                var series = new LineSeries { Title = title, Color = OxyColor.Parse(color), LineStyle = style };
                for (var k = 0; k < baseline.Band.Count; k++) if (baseline.Band[k].FrequencyHz >= p.MinimumHz && baseline.Band[k].FrequencyHz <= p.MaximumHz)
                { var v = value(k); series.Points.Add(v is >0 && double.IsFinite(v.Value) ? new(baseline.Band[k].FrequencyHz, v.Value) : DataPoint.Undefined); }
                plot.Series.Add(series);
            }
            Add("原残差", "#B76816", LineStyle.Dash, k => baseline.ResidualSamples[k].Magnitude);
            Add("精修残差", "#2458A6", LineStyle.Solid, k => (baseline.Band[k].Value-r.Samples[0][k].Value).Magnitude);
            if (noise.Values is { } std) Add("估计噪声", "#276B48", LineStyle.Dot, k => std[k]);
            SingleReviewPlot = plot;
        }
        Changed(nameof(SingleReviewSummary)); Changed(nameof(SingleReviewDetail)); Changed(nameof(SingleReviewPlot));
    }
    private void AddSingleRefinementCurves()
    {
        if (!HasAdvancedReconstruction || AdvancedModal is not { } baseline) return;
        if (AnalysisResultPlot?.Series.OfType<LineSeries>().FirstOrDefault(s => s.Title == "拟合") is { } active) { active.Title = baseline.ResultOrigin; active.LineStyle = LineStyle.Solid; }
        if (AnalysisResidualPlot?.Series.OfType<LineSeries>().FirstOrDefault() is { } activeResidual) activeResidual.Title = baseline.ResultOrigin + "残差";
        if (!ShowSingleRefinementComparison || baseline.CurrentResult == SingleModalResultKind.Original) return;
        var name = "原重构（供比较）";
        var samples = baseline.Samples;
        var line = new LineSeries { Title = name, Color = OxyColor.Parse("#276B48"), LineStyle = LineStyle.Dash, StrokeThickness = 1.8 };
        var residual = new LineSeries { Title = name + "残差", Color = OxyColor.Parse("#276B48"), LineStyle = LineStyle.Dash };
        for (var k = 0; k < samples.Count; k++)
        {
            var s = samples[k]; var row = new AnalysisInputRow(s.FrequencyHz, s.Value);
            var value = AnalysisCurve.Kind switch { CurveKind.Real => row.Real, CurveKind.Imaginary => row.Imaginary, CurveKind.Phase => row.PhaseDegrees, _ => row.Magnitude };
            line.Points.Add(new(s.FrequencyHz, value ?? double.NaN));
            residual.Points.Add(new(s.FrequencyHz, (AdvancedModal.Band[k].Value-s.Value).Magnitude));
        }
        AnalysisResultPlot?.Series.Add(line); AnalysisResidualPlot?.Series.Add(residual);
        if (AnalysisResidualPlot is { } plot) plot.Legends.Add(new Legend { LegendPosition=LegendPosition.TopCenter, LegendPlacement=LegendPlacement.Outside, LegendOrientation=LegendOrientation.Horizontal });
    }
}
