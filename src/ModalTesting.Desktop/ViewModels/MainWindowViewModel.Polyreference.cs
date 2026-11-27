using System.ComponentModel;
using System.Globalization;
using System.Numerics;
using ModalTesting.Core.Models;
using ModalTesting.Numerics.ModalFitting;
using ModalTesting.Storage.Exports;
using OxyPlot;
using OxyPlot.Axes;
using OxyPlot.Legends;
using OxyPlot.Series;
using OxyPlot.Annotations;

namespace ModalTesting.Desktop.ViewModels;

public sealed record CommonMethodOption(int Id, string Label);
public sealed record PolyreferenceCellRow(int Index, string Name, string Response, string Reference, double? ErrorPercent);
public sealed class PolyreferenceCandidateRow(PolyreferencePole pole, bool included, Func<bool> editable, Action changed, int required = 2, PolyreferenceGroup? group = null) : INotifyPropertyChanged
{
    private bool included = included;
    public PolyreferencePole Pole { get; } = pole;
    public PolyreferenceGroup? Group { get; } = group;
    public bool Included { get => included; set { if (editable() && included != value) { included = value; PropertyChanged?.Invoke(this, new(nameof(Included))); changed(); } } }
    public double DampingPercent => Pole.DampingRatio * 100;
    public string State => Pole.RepeatedCluster ? Group?.Recommended == true ? $"组联合连续 {Group.StableTransitions}/{required}" : "重复组 · 查看组依据" : Pole.StableTransitions > 0 ? $"连续 {Pole.StableTransitions}/{required} · {(Pole.StableTransitions >= required ? "达推荐门槛" : "待继续验证")}" : Pole.PreviousIndex is null ? "新候选" : "未联合通过";
    public event PropertyChangedEventHandler? PropertyChanged;
}

public sealed partial class MainWindowViewModel
{
    private bool usePolyreference;
    private string polyLowDegree = "2", polyHighDegree = "12", polyFrequencyTolerance = "1", polyDampingTolerance = "10", polyMac = "0.95", polyTransitions = "2";
    private PolyreferenceCandidateRow? polyCandidate;
    private PolyreferenceCellRow? polyCell;
    private PolyreferencePole? polyMode;
    public IReadOnlyList<CommonMethodOption> CommonMethods { get; } = [new(0, "局部共同拟合 · 单参考"), new(1, "共享极点 LSCF · 单参考"), new(2, "矩阵 pLSCF · 多参考")];
    public CommonMethodOption CommonMethod
    {
        get => CommonMethods[UsePolyreference ? 2 : UseSharedAdvanced ? 1 : 0];
        set
        {
            if (IsBusy || value is null || !CommonMethods.Contains(value)) return;
            usePolyreference = value.Id == 2; useSharedAdvanced = value.Id == 1;
            if (value.Id != 0) SharedSource = MultiSources[0];
            NotifyCommonMethod(); RefreshSharedCommands();
            if (HasMultipleCommonMethods) MarkWorkbenchChanged();
        }
    }
    public bool UsePolyreference => usePolyreference;
    public bool ShowSingleReferenceMethods => !UsePolyreference;
    public bool ShowSharedAdvanced => !UsePolyreference && UseSharedAdvanced;
    private void NotifyCommonMethod()
    {
        foreach (var n in new[] { nameof(CommonMethod), nameof(UsePolyreference), nameof(UseSharedAdvanced), nameof(UseSharedLocal), nameof(ShowSharedAdvanced), nameof(ShowSingleReferenceMethods), nameof(SharedSources), nameof(MatrixSectionExpanded) }) Changed(n);
        RefreshAnalysisVersions(); RefreshCommonCurrent();
    }
    public string PolyLowDegree { get => polyLowDegree; set { if (!IsBusy && Set(ref polyLowDegree, value)) RefreshPolyreferenceCommands(); } }
    public string PolyHighDegree { get => polyHighDegree; set { if (!IsBusy && Set(ref polyHighDegree, value)) RefreshPolyreferenceCommands(); } }
    public string PolyFrequencyTolerance { get => polyFrequencyTolerance; set { if (!IsBusy && Set(ref polyFrequencyTolerance, value)) RefreshPolyreferenceCommands(); } }
    public string PolyDampingTolerance { get => polyDampingTolerance; set { if (!IsBusy && Set(ref polyDampingTolerance, value)) RefreshPolyreferenceCommands(); } }
    public string PolyMac { get => polyMac; set { if (!IsBusy && Set(ref polyMac, value)) RefreshPolyreferenceCommands(); } }
    public string PolyTransitions { get => polyTransitions; set { if (!IsBusy && Set(ref polyTransitions, value)) RefreshPolyreferenceCommands(); } }
    public PolyreferenceAnalysis? Polyreference { get; private set; }
    public IReadOnlyList<PolyreferenceCandidateRow> PolyCandidates { get; private set; } = [];
    public IReadOnlyList<PolyreferenceCellRow> PolyCells { get; private set; } = [];
    public IReadOnlyList<PolyreferencePole> PolyModes => Polyreference?.Reconstruction?.Selected ?? [];
    public IReadOnlyList<SharedComplexRow> PolyShapeRows => Polyreference?.Reconstruction is { } fit && PolyMode is { } mode
        ? fit.Scan.Input.Layout.Rows.Select((d, i) => { var z = fit.RelativeComponent(fit.Selected.ToList().FindIndex(p => p.Key == mode.Key), i); return new SharedComplexRow(d.Label, z.Real, z.Imaginary, z.Magnitude, z.Phase * 180 / Math.PI); }).ToArray() : [];
    public PolyreferenceCandidateRow? PolyCandidate { get => polyCandidate; set { if (value is not null && PolyCandidates.Contains(value) && Set(ref polyCandidate, value)) { if (value.Group is not null) polyGroup = value.Group; RefreshPolyGroupView(); Changed(nameof(PolyCandidateDetail)); RebuildPolyStability(); FocusPolyPoleCommand?.Refresh(); } } }
    public PolyreferenceCellRow? PolyCell { get => polyCell; set { if (value is not null && PolyCells.Contains(value) && Set(ref polyCell, value)) RebuildPolyFit(); } }
    public PolyreferencePole? PolyMode { get => polyMode; set { if (value is not null && PolyModes.Contains(value) && Set(ref polyMode, value)) Changed(nameof(PolyShapeRows)); } }
    public PlotModel? PolyStabilityPlot { get; private set; }
    public PlotModel? PolyFitPlot { get; private set; }
    public PlotModel? PolyResidualPlot { get; private set; }
    private double? polyCursorFrequency;
    public string PolyCursorSummary { get; private set; } = "单击重构曲线定位频率，输入和残差共用游标。";
    public void SetPolyCursor(double frequency)
    {
        if (!double.IsFinite(frequency) || Polyreference is null) return;
        polyCursorFrequency = Polyreference.Scan.Input.Frequencies.MinBy(f => Math.Abs(f - frequency)); UpdatePolyCursor();
    }
    private void UpdatePolyCursor()
    {
        foreach (var plot in new[] { PolyFitPlot, PolyResidualPlot }.Where(p => p is not null))
        {
            plot!.Annotations.Clear();
            if (polyCursorFrequency is { } f) plot.Annotations.Add(new LineAnnotation { Type = LineAnnotationType.Vertical, X = f, Color = OxyColors.MediumPurple });
            plot.InvalidatePlot(false);
        }
        PolyCursorSummary = "单击重构曲线定位频率，输入和残差共用游标。";
        if (polyCursorFrequency is { } value && Polyreference is { } result && PolyCell is { } cell)
        {
            var index = result.Scan.Input.Frequencies.ToList().IndexOf(value);
            if (index >= 0)
            {
                string Read(Complex z) => $"{z.Magnitude:G6} m/N，{(z.Magnitude == 0 ? "相位不可用" : (z.Phase * 180 / Math.PI).ToString("G6") + "°")}";
                PolyCursorSummary = $"{value:G9} Hz · 输入 {Read(result.Scan.Input.Values[cell.Index][index])}" +
                    (result.Reconstruction is { } fit ? $" · 重构 {Read(fit.Samples[cell.Index][index])}" : "");
            }
        }
        Changed(nameof(PolyCursorSummary));
    }
    public bool PolySettingsChanged
    {
        get
        {
            if (Polyreference is not { } r) return false;
            try { return SharedSource.Kind != MultiModeSource.ImportedFrf || ParsePolyOptions() != r.Scan.Options ||
                double.Parse(SharedMinimum, CultureInfo.InvariantCulture) != r.Scan.Input.MinimumHz || double.Parse(SharedMaximum, CultureInfo.InvariantCulture) != r.Scan.Input.MaximumHz ||
                !SharedSelections.Where(s => s.IsSelected).Select(s => s.Id).ToHashSet().SetEquals(r.Scan.Input.Measurements.Select(m => m.Definition.Id)); }
            catch (Exception e) when (e is FormatException or OverflowException) { return true; }
        }
    }
    public string PolySettingsStatus => Polyreference is null ? "待扫描：使用上方频响项和频段，并确认矩阵测量条件。" : PolySettingsChanged
        ? "待重新扫描：输入、频段或判据已改变。图表、候选重构、保存与导出仍对应下面的已计算输入。"
        : !MatrixConditionsConfirmed ? "当前参数与已计算扫描一致；下次扫描前需要重新确认矩阵测量条件。" : "当前设置与已计算扫描一致。";
    public string PolySummary => Polyreference is not { } r ? "尚无多参考扫描结果。" :
        $"已计算：{r.Scan.Input.Layout.Rows.Count} 响应 × {r.Scan.Input.Layout.Columns.Count} 参考 · {r.Scan.Input.MinimumHz:G8}—{r.Scan.Input.MaximumHz:G8} Hz · 多项式次数 {r.Scan.Options.MinimumDegree}—{r.Scan.Options.MaximumDegree}\n" +
        $"参考列奇异值比 {r.Scan.ReferenceSingularRatio:G4}（秩诊断，不是信噪比）。" + (r.Reconstruction is { } fit ? $"已重构 {fit.Selected.Count} 个候选；最大逐格相对误差 {100 * fit.RelativeErrors.Where(e => e is not null).DefaultIfEmpty().Max():G5}%。" : "尚未提交重构。") +
        "\n使用正轴 SI 矩阵，不独立归一化各条频响。稳定候选仍需检查激励、相干和重构质量。";
    public string PolySelectionSummary => $"待重构勾选 {PolyCandidates.Count(r => r.Included)} 个；已重构 {PolyModes.Count} 个。勾选草稿不会替代已保存重构；建议每条稳定链只选一个代表。";
    public string PolyEvidence => Polyreference is not { } r ? "" : string.Join("\n", r.Scan.Orders.Select(o =>
        $"次数 {o.Degree}（伴随维度 {o.CompanionDimension}）：" + (o.Failure ?? $"保留 {o.Poles.Count} 个候选，有效秩 {o.EffectiveRank}，方程相对误差 {o.EquationRelativeError:G4}"))) +
        "\n" + string.Join("\n", r.Scan.Input.Measurements.SelectMany(m => m.Data.SignalTransfer?.Spectrum.Warnings.Select(w => m.Definition.Name + "：" + w) ?? []));
    public string PolyCandidateDetail
    {
        get
        {
            if (PolyCandidate is not { } row || Polyreference is not { } r) return "选择候选行或点击稳定图查看依据；选中行不会自动勾选。";
            var p = row.Pole; var o = r.Scan.Options;
            string Change(double? value) => value is null ? "无前次比较" : value.Value.ToString("P3", CultureInfo.InvariantCulture);
            return $"{p.FrequencyHz:G9} Hz · 阻尼 {p.DampingRatio:P5} · 次数 {p.Degree} · {(PolyModes.Any(m => m.Key == p.Key) ? "已重构" : "尚未提交重构")}\n" +
                $"频率变化 {Change(p.FrequencyChange)} / 门槛 {o.FrequencyTolerance:P2}；阻尼变化 {Change(p.DampingChange)} / 门槛 {o.DampingTolerance:P1}；参与 MAC {p.ParticipationMac?.ToString("G6") ?? "不可用"} / 门槛 {o.ParticipationMacMinimum:G4}。\n" +
                $"联合连续 {p.StableTransitions} / 要求 {o.StableTransitions}；特征对残差 {p.EigenpairResidual:G4}。" +
                (p.RepeatedCluster ? "重复/近重复簇：分量基底可能不唯一，不作单向量稳定推荐；需要共同重构复核。" : p.StableTransitions < o.StableTransitions ? "未达到推荐条件，仍可人工选择复核。" : "满足当前稳定门槛，不代表已确认真实模态。") +
                $"\n共振半宽内 {r.Scan.Input.Frequencies.Count(f => Math.Abs(f - p.FrequencyHz) <= p.FrequencyHz * p.DampingRatio)} 个频点；频点少或靠近频段边缘时阻尼需复核。\n参考参与分量（整体尺度/相位已归一）：\n" +
                string.Join("\n", p.Participation.Select((z, j) => $"{r.Scan.Input.Layout.Columns[j].Label}：{z.Real:G6} + ({z.Imaginary:G6})i"));
        }
    }
    public RelayCommand ScanPolyCommand { get; private set; } = null!;
    public RelayCommand SuggestPolyCommand { get; private set; } = null!;
    public RelayCommand ReconstructPolyCommand { get; private set; } = null!;
    public RelayCommand ClearPolyCommand { get; private set; } = null!;
    public RelayCommand ExportPolyCommand { get; private set; } = null!;
    public RelayCommand CancelPolyCommand { get; private set; } = null!;
    public RelayCommand ResetPolyZoomCommand { get; private set; } = null!;
    public RelayCommand FocusPolyPoleCommand { get; private set; } = null!;
    public IReadOnlyList<string> PolyCurveChoices { get; } = ["幅值", "相位", "实部", "虚部"];
    private string polyCurve = "幅值";
    public string PolyCurve { get => polyCurve; set { if (PolyCurveChoices.Contains(value) && Set(ref polyCurve, value)) RebuildPolyFit(); } }
    public string PolyInputError { get; private set; } = "";
    private void InitializePolyreference()
    {
        InitializePolyGroups();
        InitializeMatrixDynamics();
        ResetPolyZoomCommand = new(() => { PolyStabilityPlot?.ResetAllAxes(); PolyStabilityPlot?.InvalidatePlot(false); }, () => PolyStabilityPlot is not null);
        FocusPolyPoleCommand = new(() =>
        {
            if (PolyCandidate is not { } row || Polyreference is not { } r) return;
            var f = row.Pole.FrequencyHz; var half = Math.Max(4 * f * row.Pole.DampingRatio, (r.Scan.Input.MaximumHz - r.Scan.Input.MinimumHz) * .01);
            PolyStabilityPlot!.Axes.First(a => a.Position == AxisPosition.Bottom).Zoom(Math.Max(r.Scan.Input.MinimumHz, f-half), Math.Min(r.Scan.Input.MaximumHz, f+half)); PolyStabilityPlot.InvalidatePlot(false);
            SetPolyCursor(f);
        }, () => !IsBusy && PolyCandidate is not null);
        ScanPolyCommand = new(() => _ = ScanPolyreferenceAsync(), () => !IsBusy && MatrixConditionsConfirmed && PolyInputError.Length == 0 && SharedSource.Kind == MultiModeSource.ImportedFrf);
        SuggestPolyCommand = new(SuggestPolyreference, () => !IsBusy && Polyreference is not null);
        ReconstructPolyCommand = new(() => _ = ReconstructPolyreferenceAsync(), () => !IsBusy && Polyreference is not null && PolyCandidates.Any(r => r.Included));
        ClearPolyCommand = new(() => { RestorePolyreference(null); MarkProjectChanged(); }, () => !IsBusy && Polyreference is not null);
        ExportPolyCommand = new(() => { SelectedExportSource = ExportSources.Single(s => s.Kind == ExportSource.PolyreferenceModes); ShowExportDiagnostics=false; SelectedExportContent = ExportContents.First(); SelectedTab = 6; }, () => !IsBusy && Polyreference is not null);
        CancelPolyCommand = new(CancelSharedModal, () => IsBusy && sharedCancellation is not null);
    }
    private PolyreferenceScanOptions ParsePolyOptions() => new(int.Parse(PolyLowDegree, CultureInfo.InvariantCulture), int.Parse(PolyHighDegree, CultureInfo.InvariantCulture),
        double.Parse(PolyFrequencyTolerance, CultureInfo.InvariantCulture) / 100, double.Parse(PolyDampingTolerance, CultureInfo.InvariantCulture) / 100,
        double.Parse(PolyMac, CultureInfo.InvariantCulture), int.Parse(PolyTransitions, CultureInfo.InvariantCulture));
    public async Task ScanPolyreferenceAsync(CancellationToken token = default)
    {
        if (IsBusy) return;
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(token); sharedCancellation = cancel;
        try
        {
            if (SharedSource.Kind != MultiModeSource.ImportedFrf) throw new ArgumentException("请先将 H1 加入工程，选择当前频响项。");
            var ids = SharedSelections.Where(s => s.IsSelected).Select(s => s.Id).ToHashSet();
            var input = new FrfMatrixInput(CaptureProject().Measurements.Where(m => ids.Contains(m.Definition.Id)), double.Parse(SharedMinimum, CultureInfo.InvariantCulture), double.Parse(SharedMaximum, CultureInfo.InvariantCulture), MatrixConditionsConfirmed);
            var options = ParsePolyOptions(); options.Validate(input);
            IsBusy = true; ErrorMessage = ""; StatusText = "正在扫描多参考矩阵…";
            var result = await PolyreferenceModalIdentifier.ScanAsync(input, options, cancel.Token, new Progress<int>(degree =>
            { if (ReferenceEquals(sharedCancellation, cancel)) StatusText = $"多参考扫描：多项式次数 {degree}/{options.MaximumDegree}…"; }));
            cancel.Token.ThrowIfCancellationRequested(); RestorePolyreference(new(result)); CommonWorkflowStep=1; MarkProjectChanged();
            StatusText = "多参考扫描完成；请选择候选并重构，Ctrl+S 保存扫描。";
        }
        catch (OperationCanceledException) { StatusText = "已取消多参考扫描，原结果保留。"; }
        catch (Exception e) when (e is ArgumentException or FormatException or OverflowException or MathNet.Numerics.NonConvergenceException) { ErrorMessage = "无法多参考扫描：" + e.Message; }
        finally { sharedCancellation = null; IsBusy = false; RefreshPolyreferenceCommands(); }
    }
    public async Task ReconstructPolyreferenceAsync(CancellationToken token = default)
    {
        if (IsBusy || Polyreference is not { } result) return;
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(token); sharedCancellation = cancel;
        var keys = PolyCandidates.Where(r => r.Included).Select(r => r.Pole.Key).ToArray();
        try
        {
            IsBusy = true; ErrorMessage = ""; StatusText = "正在联合重构矩阵频响…";
            var fit = await Task.Run(() => PolyreferenceReconstructor.Reconstruct(result.Scan, keys, cancel.Token), cancel.Token);
            cancel.Token.ThrowIfCancellationRequested(); RestorePolyreference(new(result.Scan, fit), restoreSettings: false); CommonWorkflowStep=2; MarkProjectChanged();
            StatusText = "多参考重构完成；请复核各组合误差并保存工程。";
        }
        catch (OperationCanceledException) { StatusText = "已取消重构，原结果保留。"; }
        catch (Exception e) when (e is ArgumentException or ArithmeticException or MathNet.Numerics.NonConvergenceException) { ErrorMessage = "无法多参考重构：" + e.Message; }
        finally { sharedCancellation = null; IsBusy = false; RefreshPolyreferenceCommands(); }
    }
    private void SuggestPolyreference()
    {
        if (Polyreference is not { } result) return;
        var known = result.Scan.Poles.ToDictionary(p => p.Key); var used = new HashSet<string>(); var keys = new HashSet<string>();
        foreach (var p in result.Scan.Poles.Where(p => !p.RepeatedCluster && p.StableTransitions >= result.Scan.Options.StableTransitions)
            .OrderByDescending(p => p.StableTransitions).ThenByDescending(p => p.Degree).ThenBy(p => p.FrequencyHz))
        {
            if (used.Contains(p.Key) || keys.Count >= 32) continue;
            keys.Add(p.Key); var cursor = p;
            while (true) { used.Add(cursor.Key); if (cursor.PreviousIndex is not { } i || !known.TryGetValue($"{cursor.Degree - 2}:{i}", out cursor!)) break; }
        }
        var groupUsed = new HashSet<string>();
        foreach (var group in PolyGroups.Where(g => g.Recommended).OrderByDescending(g => g.StableTransitions).ThenByDescending(g => g.Degree))
        {
            if (group.Members.Any(groupUsed.Contains) || keys.Count + group.Members.Count > 32) continue;
            keys.UnionWith(group.Members); groupUsed.UnionWith(GroupChainMembers(group));
        }
        foreach (var row in PolyCandidates) row.Included = keys.Contains(row.Pole.Key);
        StatusText = keys.Count == 0 ? "没有达到当前门槛的候选；请查看组依据，参考空间无区分力时需要人工复核。" : "已勾选稳定链与可判别稳定组的代表；尚未重构或保存。";
    }
    private void RestorePolyreference(PolyreferenceAnalysis? result, bool restoreSettings = true)
    {
        Polyreference = result; polyCursorFrequency = null;
        if (result is null && restoringProject)
        {
            polyLowDegree = "2"; polyHighDegree = "12"; polyFrequencyTolerance = "1";
            polyDampingTolerance = "10"; polyMac = "0.95"; polyTransitions = "2";
        }
        if (result is not null && restoreSettings)
        {
            matrixDynamicsExpanded = result.RealModal is not null;
            usePolyreference = true; sharedSource = MultiSources[0];
            var input = result.Scan.Input; var options = result.Scan.Options;
            sharedMinimum = input.MinimumHz.ToString("G17", CultureInfo.InvariantCulture); sharedMaximum = input.MaximumHz.ToString("G17", CultureInfo.InvariantCulture);
            polyLowDegree = options.MinimumDegree.ToString(CultureInfo.InvariantCulture); polyHighDegree = options.MaximumDegree.ToString(CultureInfo.InvariantCulture);
            polyFrequencyTolerance = (100 * options.FrequencyTolerance).ToString("G17", CultureInfo.InvariantCulture); polyDampingTolerance = (100 * options.DampingTolerance).ToString("G17", CultureInfo.InvariantCulture);
            polyMac = options.ParticipationMacMinimum.ToString("G17", CultureInfo.InvariantCulture); polyTransitions = options.StableTransitions.ToString(CultureInfo.InvariantCulture);
            RefreshSharedSelections(reset: true);
            foreach (var selection in SharedSelections) selection.IsSelected = input.Measurements.Any(m => m.Definition.Id == selection.Id);
            matrixConditionsConfirmed = true;
        }
        PolyCandidates = result?.Scan.Poles.OrderBy(p => p.FrequencyHz).ThenBy(p => p.Degree).Select(p => new PolyreferenceCandidateRow(p,
            result.Reconstruction?.Selected.Any(s => s.Key == p.Key) == true, () => !IsBusy, PolySelectionChanged, result.Scan.Options.StableTransitions,
            result.Scan.Groups.FirstOrDefault(g => g.Members.Contains(p.Key)))).ToArray() ?? [];
        polyCandidate = PolyCandidates.FirstOrDefault(r => r.Pole.Key == polyCandidate?.Pole.Key) ?? PolyCandidates.FirstOrDefault();
        polyGroup = PolyGroups.FirstOrDefault(g => g.Key == polyGroup?.Key) ?? PolyGroups.FirstOrDefault();
        RefreshPolyGroupView();
        PolyCells = result?.Scan.Input.Measurements.Select((m, c) => new PolyreferenceCellRow(c, m.Definition.Name,
            result.Scan.Input.Layout.Rows[c / result.Scan.Input.Layout.Columns.Count].Label, result.Scan.Input.Layout.Columns[c % result.Scan.Input.Layout.Columns.Count].Label, 100 * result.Reconstruction?.RelativeErrors[c])).ToArray() ?? [];
        polyCell = PolyCells.FirstOrDefault(c => c.Index == polyCell?.Index) ?? PolyCells.FirstOrDefault();
        polyMode = PolyModes.FirstOrDefault(p => p.Key == polyMode?.Key) ?? PolyModes.FirstOrDefault();
        foreach (var n in new[] { nameof(Polyreference), nameof(PolyCandidates), nameof(PolyCandidate), nameof(PolyCandidateDetail), nameof(PolyCells), nameof(PolyCell), nameof(PolyModes), nameof(PolyMode), nameof(PolyShapeRows), nameof(PolySummary), nameof(PolyEvidence), nameof(PolyLowDegree), nameof(PolyHighDegree), nameof(PolyFrequencyTolerance), nameof(PolyDampingTolerance), nameof(PolyMac), nameof(PolyTransitions), nameof(SharedMinimum), nameof(SharedMaximum), nameof(SharedSource), nameof(MatrixConditionsConfirmed) }) Changed(n);
        PolyStabilityPlot = null;
        NotifyCommonMethod(); RefreshMatrixPreview(); RebuildPolyStability(); RebuildPolyFit(); RefreshPolyreferenceCommands(); RefreshMatrixDynamics(); RefreshExportState();
    }
    private void PolySelectionChanged() { RefreshPolyreferenceCommands(); RefreshMatrixDynamics(); RebuildPolyStability(); }
    private void RefreshPolyreferenceCommands()
    {
        RefreshCommonCommands();
        try
        {
            var ids = SharedSelections.Where(s => s.IsSelected).Select(s => s.Id).ToHashSet();
            var input = new FrfMatrixInput(measurements.Where(m => ids.Contains(m.Definition.Id)), double.Parse(SharedMinimum, CultureInfo.InvariantCulture), double.Parse(SharedMaximum, CultureInfo.InvariantCulture), true);
            ParsePolyOptions().Validate(input); PolyInputError = "";
        }
        catch (Exception e) when (e is ArgumentException or FormatException or OverflowException) { PolyInputError = e.Message; }
        Changed(nameof(PolyInputError)); ResetPolyZoomCommand?.Refresh(); FocusPolyPoleCommand?.Refresh();
        SelectPolyGroupCommand?.Refresh();
        OpenMatrixDynamicsCommand?.Refresh(); FitMatrixDynamicsCommand?.Refresh(); ExportMatrixDynamicsCommand?.Refresh();
        ScanPolyCommand?.Refresh(); SuggestPolyCommand?.Refresh(); ReconstructPolyCommand?.Refresh(); ClearPolyCommand?.Refresh(); ExportPolyCommand?.Refresh(); CancelPolyCommand?.Refresh();
        Changed(nameof(PolySettingsChanged)); Changed(nameof(PolySettingsStatus)); Changed(nameof(PolySelectionSummary));
    }
    private void InvalidatePolyreferenceIfChanged()
    {
        if (Polyreference is null || restoringProject) return;
        var current = measurements.Select(m => m.Definition.Id == CurrentMeasurement?.Id ? new Measurement(CurrentMeasurement!, CaptureMeasurementData()) : m);
        if (!Polyreference.Scan.Input.Matches(current))
        {
            matrixConditionsConfirmed = false;
            RestorePolyreference(null);
        }
    }
    public void SelectPolyreferencePole(string key) { if (PolyCandidates.FirstOrDefault(r => r.Pole.Key == key) is { } row) PolyCandidate = row; }
    private void RebuildPolyStability()
    {
        if (Polyreference is { } result)
        {
            var plot = PolyStabilityPlot ?? new PlotModel { Title = "pLSCF 稳定图 · 次数不是模态数", TitleFontSize = 14, DefaultFont = "Microsoft YaHei UI" };
            plot.Series.Clear(); plot.Legends.Clear();
            if (plot.Axes.Count == 0)
            {
            plot.Axes.Add(new LinearAxis { Position = AxisPosition.Bottom, Title = "频率 (Hz)", Minimum = result.Scan.Input.MinimumHz, Maximum = result.Scan.Input.MaximumHz });
            plot.Axes.Add(new LinearAxis { Position = AxisPosition.Left, Title = "多项式次数", Minimum = result.Scan.Options.MinimumDegree - 1, Maximum = result.Scan.Options.MaximumDegree + 1, MajorStep = 2 });
            }
            foreach (var group in PolyCandidates.GroupBy(r => r.Group?.Recommended == true ? 3 : r.Pole.RepeatedCluster ? 2 : r.Pole.StableTransitions >= result.Scan.Options.StableTransitions ? 1 : 0))
            {
                var series = new ScatterSeries { Title = group.Key == 3 ? "组稳定候选" : group.Key == 2 ? "重复组待复核" : group.Key == 1 ? "稳定候选" : "待复核", MarkerType = group.Key >= 2 ? MarkerType.Diamond : group.Key == 1 ? MarkerType.Circle : MarkerType.Cross, MarkerSize = 4, MarkerFill = group.Key is 1 or 3 ? OxyColors.SeaGreen : OxyColors.SteelBlue };
                foreach (var r in group) series.Points.Add(new(r.Pole.FrequencyHz, r.Pole.Degree)); plot.Series.Add(series);
            }
            var included = new ScatterSeries { Title = "已勾选", MarkerType = MarkerType.Square, MarkerSize = 7, MarkerFill = OxyColors.Transparent, MarkerStroke = OxyColors.DarkOrange, MarkerStrokeThickness = 2 };
            foreach (var r in PolyCandidates.Where(r => r.Included)) included.Points.Add(new(r.Pole.FrequencyHz, r.Pole.Degree)); plot.Series.Add(included);
            if (PolyCandidate?.Group is { } selectedGroup)
            {
                var members = GroupChainMembers(selectedGroup);
                var line = new LineSeries { Title = "当前组匹配链", Color = OxyColors.MediumPurple, MarkerType = MarkerType.Diamond, MarkerSize = 5 };
                foreach (var g in PolyGroups.Where(g => g.Members.Any(members.Contains)).OrderBy(g => g.Degree)) line.Points.Add(new(g.FrequencyHz, g.Degree));
                plot.Series.Add(line);
            }
            else if (PolyCandidate is { } selected)
            {
                var chain = new LineSeries { Title = "当前匹配链", Color = OxyColors.MediumPurple, StrokeThickness = 2, MarkerType = MarkerType.Circle, MarkerSize = 4 };
                var map = result.Scan.Poles.ToDictionary(p => p.Key); var p = selected.Pole; var values = new List<PolyreferencePole> { p };
                while (p.PreviousIndex is { } i && map.TryGetValue($"{p.Degree - 2}:{i}", out p!)) values.Add(p);
                p = selected.Pole;
                while (result.Scan.Poles.FirstOrDefault(q => q.Degree == p.Degree + 2 && q.PreviousIndex == p.Index) is { } next) { values.Add(next); p = next; }
                foreach (var v in values.OrderBy(v => v.Degree)) chain.Points.Add(new(v.FrequencyHz, v.Degree)); plot.Series.Add(chain);
            }
            plot.Legends.Add(new Legend { LegendPosition = LegendPosition.TopRight }); PolyStabilityPlot = plot; plot.InvalidatePlot(true);
        }
        Changed(nameof(PolyStabilityPlot));
    }
    private void RebuildPolyFit()
    {
        PolyFitPlot = PolyResidualPlot = null;
        if (Polyreference is { } result && PolyCell is { } cell)
        {
            var plot = new PlotModel { Title = cell.Reference + " → " + cell.Response, TitleFontSize = 14, DefaultFont = "Microsoft YaHei UI" };
            var residual = new PlotModel { Title = "复数残差幅值", TitleFontSize = 14, DefaultFont = "Microsoft YaHei UI" };
            foreach (var model in new[] { plot, residual }) { model.Axes.Add(new LinearAxis { Position = AxisPosition.Bottom, Title = "频率 (Hz)" }); model.Axes.Add(new LinearAxis { Position = AxisPosition.Left, Title = "幅值 (m/N)" }); }
            plot.Axes[1].Title = PolyCurve == "相位" ? "相位 (°)" : PolyCurve + " (m/N)";
            double Y(Complex value) => ModalCurveValue(value, PolyCurve);
            var actual = new LineSeries { Title = "输入" }; var fitted = new LineSeries { Title = "重构", LineStyle = LineStyle.Dash }; var delta = new LineSeries();
            for (var k = 0; k < result.Scan.Input.Frequencies.Count; k++)
            {
                var f = result.Scan.Input.Frequencies[k]; var h = result.Scan.Input.Values[cell.Index][k]; actual.Points.Add(new(f, Y(h)));
                if (result.Reconstruction is { } fit) { var predicted = fit.Samples[cell.Index][k]; fitted.Points.Add(new(f, Y(predicted))); delta.Points.Add(new(f, (h - predicted).Magnitude)); }
            }
            plot.Series.Add(actual); if (result.Reconstruction is not null) plot.Series.Add(fitted); plot.Legends.Add(new Legend()); residual.Series.Add(delta);
            PolyFitPlot = plot; PolyResidualPlot = result.Reconstruction is null ? null : residual;
        }
        UpdatePolyCursor(); Changed(nameof(PolyFitPlot)); Changed(nameof(PolyResidualPlot)); RebuildMatrixDynamicsPlot();
    }
}
