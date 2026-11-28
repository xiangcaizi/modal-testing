using System.ComponentModel;
using System.Globalization;
using ModalTesting.Core.Models;
using ModalTesting.Numerics.ModalFitting;
using OxyPlot;
using OxyPlot.Axes;
using OxyPlot.Series;

namespace ModalTesting.Desktop.ViewModels;

public sealed record ModalIdentificationOption(ModalIdentificationMethod Method, string Label);

public sealed class AdvancedPoleRow(ModalPole pole, bool selected, Action changed, SharedPoleEvidence? consistency = null, SharedCandidateEvidence? review = null, SingleCandidateEvidence? singleReview = null, Action<AdvancedPoleRow>? selectionChanged = null) : INotifyPropertyChanged
{
    private bool included = selected;
    public ModalPole Pole { get; } = pole;
    public bool Included { get => included; set { if (included == value) return; included = value; PropertyChanged?.Invoke(this,new(nameof(Included))); selectionChanged?.Invoke(this); changed(); } }
    public SharedPoleEvidence? Consistency { get; } = consistency;
    public SharedCandidateEvidence? Review { get; } = review;
    public SingleCandidateEvidence? SingleReview { get; } = singleReview;
    public string SingleState => SingleReview?.Status switch { SharedCandidateStatus.Recommended => "满足推荐", SharedCandidateStatus.NeedsReview => "待复核", SharedCandidateStatus.NotRecommended => "不推荐", _ => "旧规则" };
    public string ChainKey { get; internal set; } = pole.Key;
    public int ChainSize { get; internal set; } = 1;
    public string MacText => Consistency?.Mac?.ToString("G5",CultureInfo.InvariantCulture) ?? "—";
    public string CombinedState => Review?.Status switch { SharedCandidateStatus.Recommended => "满足推荐", SharedCandidateStatus.NeedsReview => "待复核", SharedCandidateStatus.NotRecommended => "不推荐", _ => Consistency is null ? "未检查响应" : Consistency.Passed ? "旧规则通过" : State };
    public string JointCount => Review?.RecommendationConsecutive.ToString() ?? Consistency?.Consecutive.ToString() ?? "—";
    public string StructuralCount => Review?.StructuralConsecutive.ToString() ?? "—";
    public string State => Pole.Stability switch { PoleStability.FrequencyAndDamping => "频率+阻尼", PoleStability.Frequency => "仅频率", _ => "新极点" };
    public string Evidence => $"相邻阶次 Δf：{(Pole.FrequencyChange is { } f ? (f*100).ToString("G4") + "%" : "无匹配")}；Δ阻尼：{(Pole.DampingChange is { } z ? (z*100).ToString("G4") + "%" : "无匹配")}；连续比较 {Pole.Consecutive} 次";
    public event PropertyChangedEventHandler? PropertyChanged;
}

public sealed partial class MainWindowViewModel
{
    private CancellationTokenSource? advancedCancellation;
    private string advancedLowOrder = "4", advancedHighOrder = "24", advancedFrequencyTolerance = "1", advancedDampingTolerance = "10";
    public string AdvancedLowOrder { get => advancedLowOrder; set { if (!IsBusy && Set(ref advancedLowOrder,value)) RefreshSingleRefinementCommands(); } }
    public string AdvancedHighOrder { get => advancedHighOrder; set { if (!IsBusy && Set(ref advancedHighOrder,value)) RefreshSingleRefinementCommands(); } }
    public string AdvancedFrequencyTolerance { get => advancedFrequencyTolerance; set { if (!IsBusy && Set(ref advancedFrequencyTolerance,value)) RefreshSingleRefinementCommands(); } }
    public string AdvancedDampingTolerance { get => advancedDampingTolerance; set { if (!IsBusy && Set(ref advancedDampingTolerance,value)) RefreshSingleRefinementCommands(); } }
    public AdvancedModalResult? AdvancedModal { get; private set; }
    public bool IsAdvancedAnalysis => AnalysisMethod.Kind == AnalysisFitKind.Advanced;
    public bool HasAnyReconstruction => HasLocalAnalysisResult || HasAdvancedReconstruction;
    public bool HasLocalAnalysisResult => !IsAdvancedAnalysis && HasAnalysisResult;
    public bool HasAdvancedScan => IsAdvancedAnalysis && AnalysisSource.Kind == MultiModeSource.ImportedFrf && AdvancedModal is not null;
    public bool HasAdvancedReconstruction => HasAdvancedScan && AdvancedModal!.Selected.Count > 0;
    public IReadOnlyList<AdvancedPoleRow> AdvancedRows { get; private set; } = [];
    public IReadOnlyList<CurrentModalParameter> CurrentModalParameters => HasAdvancedReconstruction ? AdvancedModal!.CurrentParameters : [];
    public string CurrentModalParameterSummary => "当前结果：" + (AdvancedModal?.ResultOrigin ?? "尚未计算") +
        (SingleSelectionPending || SingleScanPending ? " · 设置有修改，下表仍为已计算结果。" : "");
    public string AdvancedSelectionSummary => $"已勾选 {AdvancedRows.Count(r => r.Included)} 个候选 · 已计算 {AdvancedModal?.Selected.Count ?? 0} 个模态";
    public string AdvancedSummary => AdvancedModal is not { } scan ? "尚无阶次扫描。" :
        $"{scan.Options.MethodLabel} · 模型阶次 {scan.Options.MinimumOrder}—{scan.Options.MaximumOrder}（步长 2） · 实际计算 {scan.Band[0].FrequencyHz:G8}—{scan.Band[^1].FrequencyHz:G8} Hz\n" +
        (scan.CurrentRelativeError is { } error ? $"已选 {scan.Selected.Count} 个极点 · 当前使用{scan.ResultOrigin} · 复数相对误差 {100*error:G5}%。" : "扫描完成，尚未选择极点重构。");
    public string AdvancedCriteria => AdvancedModal is not { } scan ? "" :
        $"频率容差 {scan.Options.FrequencyTolerance:P2}；阻尼容差 {scan.Options.DampingTolerance:P1}；推荐需连续通过 {scan.Options.StableTransitions} 次比较。稳定仅表示跨阶次重复，仍需复核激励、相干与残差。";
    public string AdvancedSelectionQuality
    {
        get
        {
            if(AdvancedModal is not { } result || result.Selected.Count==0) return "尚未提交重构；请在图表和候选列表中复核。";
            var warnings=new List<string>();
            var duplicatePairs = SingleDuplicateCandidates.Find(result, result.Selected.Select(p => p.PoleKey));
            if (duplicatePairs.Count > 0) warnings.Add($"所选模态中有 {duplicatePairs.Count} 组相近断链，可能重复；请在稳定图核对代表点。");
            if(result.RelativeError>.05) warnings.Add("重构相对误差超过 5%，请复核选段、候选数量及数据质量。");
            foreach(var p in result.SelectedPoles)
            {
                if(p.Consecutive<result.Options.StableTransitions) warnings.Add($"{p.FrequencyHz:G6} Hz：未达到连续稳定次数。");
                var width=p.FrequencyHz*p.DampingRatio; var count=result.Band.Count(b=>Math.Abs(b.FrequencyHz-p.FrequencyHz)<=width);
                if(count<5) warnings.Add($"{p.FrequencyHz:G6} Hz：共振半宽 ±{width:G4} Hz 内仅 {count} 点，阻尼需更细分辨率复核。");
                if(p.FrequencyHz-result.Band[0].FrequencyHz<2*width || result.Band[^1].FrequencyHz-p.FrequencyHz<2*width) warnings.Add($"{p.FrequencyHz:G6} Hz：靠近选段边界，共振两侧覆盖不足。");
            }
            return warnings.Count==0 ? "当前选择未触发重构误差、连续稳定次数及频点覆盖提示；这不等于测量精度已确认。" : string.Join("\n",warnings);
        }
    }
    public string AdvancedDiagnostics => AdvancedModal is not { } s ? "" : string.Join("\n", s.Orders.Select(o =>
        $"模型阶次 {o.Order}：{(o.Failure is not null ? o.Failure : o.VectorFitting is { } vf ? $"VF 保留 {o.Poles.Count} 个正频率极点；取第 {vf.BestIteration}/{vf.Iterations} 次，迁移秩 {vf.RelocationRank}/{2 * o.Order + 1}，留数秩 {vf.ResidueRank}/{o.Order + 1}，有理模型误差 {vf.RationalRelativeError:P3}" : $"保留 {o.Poles.Count} 个正频率极点，排除 {o.ExcludedPoles} 个实根/不稳定/越界根，有效秩 {o.EffectiveRank}/{o.Order}")}")) +
        "\n有效秩小于模型阶次表示过阶或病态，不能据此认定新增模态。低于约 5 个频点覆盖的共振半宽，其阻尼需更细分辨率复核。\n" +
        string.Join("\n", CurrentSignalTransfer?.Spectrum.Warnings ?? []);
    public PlotModel? AdvancedStabilityPlot { get; private set; }
    public RelayCommand SuggestAdvancedCommand { get; private set; } = null!;
    public RelayCommand ReconstructAdvancedCommand { get; private set; } = null!;
    private void InitializeAdvanced()
    {
        InitializeSingleRefinement();
        InitializeSingleCandidateReview();
        InitializeSingleScanDiagnostics();
        InitializeSingleChain();
        SuggestAdvancedCommand = new(() =>
        {
            if (AdvancedModal is null) return; var keys = AdvancedModalIdentifier.Suggest(AdvancedModal);
            foreach (var row in AdvancedRows) row.Included = keys.Contains(row.Pole.Key);
        }, () => !IsBusy && HasAdvancedScan);
        ReconstructAdvancedCommand = new(() => _ = ReconstructAdvancedAsync(), () => !IsBusy && HasAdvancedScan && !SingleScanPending && AdvancedRows.Any(r=>r.Included));
    }
    public async Task ScanAdvancedAsync(CancellationToken token = default)
    {
        if (IsBusy || Data is null || AnalysisSource.Kind != MultiModeSource.ImportedFrf) return;
        if (!TryAnalysisBand(out var low, out var high)) return;
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token); advancedCancellation = cancellation;
        try
        {
            var options = new ModalScanOptions(low, high, int.Parse(AdvancedLowOrder,CultureInfo.InvariantCulture), int.Parse(AdvancedHighOrder,CultureInfo.InvariantCulture),
                double.Parse(AdvancedFrequencyTolerance,CultureInfo.InvariantCulture)/100, double.Parse(AdvancedDampingTolerance,CultureInfo.InvariantCulture)/100)
                { Method = AdvancedIdentification.Method };
            options.Validate(); IsBusy = true; ErrorMessage = ""; StatusText = "正在扫描模型阶次…";
            var result = await AdvancedModalIdentifier.ScanAsync(Data, options, cancellation.Token, new Progress<int>(order => { if (ReferenceEquals(advancedCancellation,cancellation)) StatusText=$"正在扫描：已完成模型阶次 {order}/{options.MaximumOrder}…"; }));
            var transfer = CurrentSignalTransfer; var reviewOptions = new SingleCandidateReviewOptions(NoiseAssumptionsConfirmed: SingleCandidateNoiseConfirmed);
            StatusText = "正在计算逐阶候选质量依据…";
            result = await Task.Run(() => AdvancedModalIdentifier.AssessSingleCandidates(result, transfer, reviewOptions, cancellation.Token), cancellation.Token);
            cancellation.Token.ThrowIfCancellationRequested(); RestoreAdvanced(result); MarkProjectChanged();
            ShowAnalysisResult(MultiModeSource.ImportedFrf, AnalysisFitKind.Advanced);
            StatusText = AdvancedModalIdentifier.Suggest(result).Count == 0 ? "未找到满足推荐条件的候选，请查看识别详情。" : "识别完成，选择候选后计算模态参数。";
        }
        catch (OperationCanceledException) { StatusText = "已取消高级识别，原结果保持不变。"; }
        catch (Exception e) when (e is ArgumentException or FormatException or OverflowException) { ErrorMessage = "无法扫描：" + e.Message; }
        finally { advancedCancellation = null; IsBusy = false; RefreshAdvancedCommands(); }
    }
    public async Task ReconstructAdvancedAsync(CancellationToken token = default)
    {
        if (IsBusy || AdvancedModal is not { } scan || !HasAdvancedScan || SingleScanPending) return;
        var keys = AdvancedRows.Where(r=>r.Included).Select(r=>r.Pole.Key).ToArray();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token); advancedCancellation = cancellation;
        try
        {
            IsBusy = true; ErrorMessage = "";
            var result = await Task.Run(()=>AdvancedModalIdentifier.Reconstruct(scan,keys,cancellation.Token),cancellation.Token);
            cancellation.Token.ThrowIfCancellationRequested(); RestoreAdvanced(result); MarkProjectChanged(); RefreshAnalysisState();
            StatusText = "已计算所选模态。"; RequestSingleModalResults();
        }
        catch (OperationCanceledException) { StatusText = "已取消重构，原结果保持不变。"; }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException) { ErrorMessage = "无法重构：" + e.Message; }
        finally { advancedCancellation = null; IsBusy = false; RefreshAdvancedCommands(); }
    }
    public void CancelAdvanced() => advancedCancellation?.Cancel();
    private void RestoreAdvanced(AdvancedModalResult? scan, bool resetWorkspace = false)
    {
        AdvancedModal = scan;
        advancedIdentification = ModalIdentificationMethods.Single(m => m.Method ==
            (scan?.Options.Method ?? (resetWorkspace ? ModalIdentificationMethod.Lscf : advancedIdentification.Method)));
        Changed(nameof(AdvancedIdentification));
        Changed(nameof(AdvancedStabilityName));
        SingleRepresentatives = scan is null ? null : new(scan);
        RestoreSingleRefinement();
        RestoreRealModal();
        if (scan is not null)
        {
            advancedLowOrder = scan.Options.MinimumOrder.ToString(CultureInfo.InvariantCulture); advancedHighOrder = scan.Options.MaximumOrder.ToString(CultureInfo.InvariantCulture);
            advancedFrequencyTolerance = (100*scan.Options.FrequencyTolerance).ToString("G17",CultureInfo.InvariantCulture);
            advancedDampingTolerance = (100*scan.Options.DampingTolerance).ToString("G17",CultureInfo.InvariantCulture);
        }
        else if (resetWorkspace)
        {
            advancedLowOrder = "4"; advancedHighOrder = "24";
            advancedFrequencyTolerance = "1"; advancedDampingTolerance = "10";
        }
        if (resetWorkspace)
        {
            singleCandidateFilter = "全部"; singleCandidateAllOrders = false;
            Changed(nameof(SingleCandidateFilter)); Changed(nameof(SingleCandidateAllOrders));
        }
        foreach(var name in new[]{nameof(AdvancedLowOrder),nameof(AdvancedHighOrder),nameof(AdvancedFrequencyTolerance),nameof(AdvancedDampingTolerance)}) Changed(name);
        AdvancedRows = scan?.Poles.OrderBy(p=>p.FrequencyHz).ThenBy(p=>p.Order).Select(p=>new AdvancedPoleRow(p,scan.Selected.Any(r=>r.PoleKey==p.Key),RefreshAdvancedCommands,
            singleReview: scan.CandidateReview?.Evidence.Single(e=>e.PoleKey==p.Key), selectionChanged: SinglePoleSelectionChanged)).ToArray() ?? [];
        advancedCandidate=AdvancedRows.FirstOrDefault(r=>r.Included) ?? AdvancedRows.FirstOrDefault();
        RestoreSingleCandidateReview();
        SingleDiagnostics = scan is null ? null : new(scan); NotifySingleDiagnostics();
        Changed(nameof(AdvancedCandidate)); Changed(nameof(AdvancedCandidateDetail));
        AdvancedStabilityPlot = scan is null ? null : CreateAdvancedStabilityPlot(scan);
        UpdatePoleHighlight(false);
        foreach(var name in new[]{nameof(AdvancedModal),nameof(AdvancedRows),nameof(AdvancedStabilityPlot),nameof(AdvancedSummary),nameof(AdvancedCriteria),nameof(AdvancedSelectionQuality),nameof(AdvancedDiagnostics)}) Changed(name);
        RefreshAdvancedCommands();
    }
    private static PlotModel CreateAdvancedStabilityPlot(AdvancedModalResult scan)
    {
        var plot = new PlotModel { Title = "稳定图 · 频率与阻尼跨阶次比较", TitleFontSize=14,DefaultFont="Microsoft YaHei UI",DefaultFontSize=12,Background=OxyColors.White };
        plot.Axes.Add(new LinearAxis { Position=AxisPosition.Bottom,Title="频率 (Hz)",Minimum=scan.Options.MinimumHz,Maximum=scan.Options.MaximumHz });
        plot.Axes.Add(new LinearAxis { Position=AxisPosition.Left,Title="模型阶次（不是模态数）",Minimum=scan.Options.MinimumOrder-1,Maximum=scan.Options.MaximumOrder+1,MajorStep=2 });
        foreach (var state in Enum.GetValues<PoleStability>())
        {
            var series = new ScatterSeries { Title=state.ToString(), MarkerType=state switch {PoleStability.New=>MarkerType.Cross,PoleStability.Frequency=>MarkerType.Triangle,_=>MarkerType.Circle},
                MarkerFill=state switch {PoleStability.New=>OxyColors.Gray,PoleStability.Frequency=>OxyColor.Parse("#B76816"),_=>OxyColor.Parse("#28755B")},MarkerSize=4,
                MarkerStroke=state switch {PoleStability.New=>OxyColors.Gray,PoleStability.Frequency=>OxyColor.Parse("#B76816"),_=>OxyColor.Parse("#28755B")},MarkerStrokeThickness=1.2,
                TrackerFormatString="频率: {2:G7} Hz\n模型阶次: {4:0}" };
            foreach(var p in scan.Poles.Where(p=>p.Stability==state)) series.Points.Add(new(p.FrequencyHz,p.Order));
            plot.Series.Add(series);
        }
        return plot;
    }
    private void RefreshAdvancedCommands()
    {
        if(AdvancedStabilityPlot is { } plot)
        {
            foreach(var old in plot.Series.Where(s=>s.Title=="已勾选").ToArray()) plot.Series.Remove(old);
            var selected=new ScatterSeries {Title="已勾选",MarkerType=MarkerType.Square,MarkerSize=6,MarkerFill=OxyColors.Transparent,MarkerStroke=OxyColor.Parse("#2458A6"),MarkerStrokeThickness=2};
            foreach(var row in AdvancedRows.Where(r=>r.Included)) selected.Points.Add(new(row.Pole.FrequencyHz,row.Pole.Order));
            plot.Series.Add(selected); plot.InvalidatePlot(false);
        }
        foreach(var name in new[]{nameof(IsAdvancedAnalysis),nameof(HasLocalAnalysisResult),nameof(HasAdvancedScan),nameof(HasAdvancedReconstruction),nameof(HasAnyReconstruction),nameof(AdvancedSelectionSummary)}) Changed(name);
        Changed(nameof(CurrentModalParameters)); Changed(nameof(CurrentModalParameterSummary)); Changed(nameof(CandidateSelectionLabel));
        SuggestAdvancedCommand?.Refresh(); ReconstructAdvancedCommand?.Refresh(); SaveSingleAnalysisVersionCommand?.Refresh(); Changed(nameof(SingleVersionSaveTarget)); RefreshSingleRefinementCommands(); NotifySingleCandidateList();
    }
}
