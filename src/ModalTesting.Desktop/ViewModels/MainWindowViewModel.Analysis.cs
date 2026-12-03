using System.Globalization;
using System.Numerics;
using ModalTesting.Core.Models;
using ModalTesting.Core.Units;
using ModalTesting.Storage.Exports;
using OxyPlot;
using OxyPlot.Axes;
using OxyPlot.Legends;
using OxyPlot.Series;

namespace ModalTesting.Desktop.ViewModels;

public enum AnalysisFitKind { Single, Joint, Advanced }
public sealed record AnalysisMethodOption(AnalysisFitKind Kind, string Label);
public sealed record AnalysisModeRow(int Number, double FrequencyHz, double DampingPercent, double StaticCompliance);
public sealed record AnalysisInputRow(double FrequencyHz, Complex? Value)
{
    public double? Real => Value?.Real;
    public double? Imaginary => Value?.Imaginary;
    public double? Magnitude => Value?.Magnitude;
    public double? PhaseDegrees => Value is { Magnitude: > 0 } v ? v.Phase * 180 / Math.PI : null;
}

public sealed partial class MainWindowViewModel
{
    private sealed class AnalysisDraft(string minimum, string maximum)
    {
        public string Minimum = minimum, Maximum = maximum, Seeds = "";
    }
    private readonly Dictionary<(MultiModeSource Source, AnalysisFitKind Method), AnalysisDraft> analysisDrafts = new()
    {
        [(MultiModeSource.ImportedFrf, AnalysisFitKind.Single)] = new("", ""), [(MultiModeSource.ImpactSpectra, AnalysisFitKind.Single)] = new("100", "140")
    };
    private MultiSourceOption analysisSource = new(MultiModeSource.ImportedFrf, "当前频响项");
    private AnalysisMethodOption analysisMethod = new(AnalysisFitKind.Single, "单模态（1 阶）");
    private CurveOption analysisCurve = new(CurveKind.Magnitude, "幅值");
    private bool analysisInitialized, analysisPreviewExpanded = true;
    private double analysisPreviewMinimum, analysisPreviewMaximum;
    private AnalysisDraft CurrentAnalysisDraft => GetAnalysisDraft(AnalysisSource.Kind, AnalysisMethod.Kind);
    public IReadOnlyList<AnalysisMethodOption> AnalysisMethods { get; } =
        [new(AnalysisFitKind.Single, "单模态（1 阶）"), new(AnalysisFitKind.Joint, "多模态（2—4 阶）"), new(AnalysisFitKind.Advanced, "高级识别 · 稳定图")];
    public MultiSourceOption AnalysisSource
    {
        get => analysisSource;
        set
        {
            if (IsBusy || value is null || !MultiSources.Contains(value) || analysisSource == value) return;
            analysisSource = value;
            NotifyAnalysisDraft(); RefreshAnalysisInput(); RefreshAnalysisState(); MarkWorkbenchChanged();
        }
    }
    public AnalysisMethodOption AnalysisMethod
    {
        get => analysisMethod;
        set
        {
            if (IsBusy || value is null || !AnalysisMethods.Contains(value) || analysisMethod == value) return;
            var leaving = CurrentAnalysisDraft;
            GetAnalysisDraft(AnalysisSource.Kind, value.Kind, leaving);
            analysisMethod = value;
            NotifyAnalysisDraft(); RefreshAnalysisInput(); RefreshAnalysisState(); MarkWorkbenchChanged();
        }
    }
    public string AnalysisMinimum { get => CurrentAnalysisDraft.Minimum; set { if (!IsBusy && CurrentAnalysisDraft.Minimum != value) { CurrentAnalysisDraft.Minimum = value; Changed(); RefreshAnalysisCommands(); } } }
    public string AnalysisMaximum { get => CurrentAnalysisDraft.Maximum; set { if (!IsBusy && CurrentAnalysisDraft.Maximum != value) { CurrentAnalysisDraft.Maximum = value; Changed(); RefreshAnalysisCommands(); } } }
    public string AnalysisSeeds { get => CurrentAnalysisDraft.Seeds; set { if (!IsBusy) { CurrentAnalysisDraft.Seeds = value; Changed(); } } }
    public CurveOption AnalysisCurve
    {
        get => analysisCurve;
        set
        {
            if (!IsBusy && value is not null && Curves.Contains(value) && Set(ref analysisCurve, value))
            {
                if (AnalysisSource.Kind == MultiModeSource.ImportedFrf) SelectedCurve = value;
                RebuildAnalysisPreview(); RefreshAnalysisState();
                RebuildRealModalPlot();
            }
        }
    }
    public bool AnalysisPreviewExpanded { get => analysisPreviewExpanded; set => Set(ref analysisPreviewExpanded, value); }
    public bool IsJointAnalysis => AnalysisMethod.Kind == AnalysisFitKind.Joint;
    private SingleModeFitResult? AnalysisSingle => IsJointAnalysis || IsAdvancedAnalysis ? null : AnalysisSource.Kind == MultiModeSource.ImportedFrf ? FitResult : SpectralFit?.Fit;
    private MultiModeAnalysis? AnalysisJoint => IsJointAnalysis && MultiMode?.Source == AnalysisSource.Kind ? MultiMode : null;
    public bool HasAnalysisResult => HasAdvancedScan || AnalysisSingle is not null || AnalysisJoint is not null;
    public bool HasAnalysisInput => AnalysisSource.Kind == MultiModeSource.ImportedFrf ? HasData : HasSpectra;
    public bool CanRunAnalysis => !IsBusy && (AnalysisSource.Kind == MultiModeSource.ImportedFrf ? CanFit : !IsAdvancedAnalysis && HasSpectra)
        && (!IsAdvancedAnalysis || SingleScanInputError.Length == 0);
    public bool CanAssessAnalysis => !IsBusy && AnalysisJoint is not null;
    public string AnalysisInputSummary => AnalysisSource.Kind == MultiModeSource.ImportedFrf ? $"{FileName} · {Summary}\n{UnitSummary}"
        : HasSpectra ? $"敲击 H1 · {spectra!.AverageCount} 次平均 · Δf = {spectra.ResolutionHz:G6} Hz。预览及拟合均转换为位移/力 (m/N)，零频率不参与。"
        : "当前频响项没有旧敲击谱。新记录请在“频响与相干”计算 H1 并加入工程。";
    public string AnalysisInputPath => AnalysisSource.Kind == MultiModeSource.ImportedFrf ? SourcePath : SpectralSummary;
    public string AnalysisSourceDescription => AnalysisSource.Kind == MultiModeSource.ImpactSpectra ? "旧敲击 H1 · 加速度/力 → 位移/力 (m/N)"
        : CurrentFrfOrigin + (CurrentSignalTransfer is not null ? "\n加速度/力 → 位移/力 (m/N)" : HasData ? "\n输入物理量单位：" + Data!.SourceUnit.SiSymbol : "");
    public string AnalysisHelp => IsAdvancedAnalysis ? "先扫描，再选择跨阶次重复出现的极点并重构。模型阶次不等于物理模态数。当前入口使用本频响项的单输入单响应位移/力 FRF；旧敲击请通过新 H1 流程归档后使用。" : (AnalysisSource.Kind == MultiModeSource.ImportedFrf && HasData && !CanFit && !IsBusy
        ? "当前导入量不支持拟合，请使用位移/力 FRF。" : IsJointAnalysis
        ? "自动推荐可寻找 2—4 个候选并执行扰动检查；手动拟合需填写递增初值，用逗号分隔。候选数不等于真实模态数。"
        : "选择覆盖一个孤立共振峰两侧的频段。多个相邻峰互相影响时，可切换多模态联合拟合。")
        + (AnalysisSource.Kind == MultiModeSource.ImpactSpectra ? " H1 缺口保持为空，不能补零拟合；低频转换会放大噪声。" : "");
    public string AnalysisResultSummary => IsAdvancedAnalysis ? AdvancedSummary : AnalysisJoint is { } joint ? $"{joint.Fit.Modes.Count} 阶联合结果 · 复数相对误差 {joint.Fit.RelativeErrorPercent:G5}%"
        : AnalysisSingle is { } single ? $"单模态结果 · {single.FrequencyHz:G8} Hz · 阻尼 {single.DampingPercent:G6}% · 复数相对误差 {single.RelativeErrorPercent:G5}%"
        : "当前来源及拟合方式尚无结果。";
    public string AnalysisResultProvenance => AnalysisJoint is not null ? MultiProvenance
        : AnalysisSingle is null ? "" : AnalysisSource.Kind == MultiModeSource.ImportedFrf ? CurrentFrfOrigin + " · " + FitProvenance : "旧敲击 H1 · " + SpectralFitProvenance;
    public string AnalysisQuality => AnalysisJoint is not null ? MultiQuality : AnalysisSingle is null ? ""
        : (AnalysisSource.Kind == MultiModeSource.ImportedFrf ? FitQuality + "\n" + string.Join("\n", CurrentSignalTransfer?.Spectrum.Warnings ?? []) : SpectralFitQuality + "\n" + SpectralWarnings);
    public string AnalysisBackground
    {
        get
        {
            var background = AnalysisSingle?.Background ?? AnalysisJoint?.Fit.Background;
            var error = AnalysisSingle?.VariationError ?? AnalysisJoint?.Fit.VariationError;
            return background is { } b ? $"局部背景 (m/N)：{b.Real:G7} + ({b.Imaginary:G7})i；去均值相对误差 {100 * error:G5}%。" : "";
        }
    }
    public string AnalysisResultNote => "结果曲线使用已提交的实际拟合频段。修改分析设置中的频段或初值不会改写旧结果。当前频响项的单模态结果按来源分别保留；联合结果保留最近一次成功拟合，新联合结果会替换它。";
    public string AnalysisOtherResult => IsJointAnalysis && MultiMode is { } other && AnalysisJoint is null
        ? $"另有一份{(other.Source == MultiModeSource.ImportedFrf ? CurrentFrfOrigin : "旧敲击 H1")}联合结果，可切换来源查看。" : "";
    public string AnalysisPreviewSummary { get; private set; } = "尚无输入。";
    public string AnalysisTableUnit => AnalysisSource.Kind == MultiModeSource.ImportedFrf ? TableUnit : "m/N";
    public IReadOnlyList<AnalysisInputRow> AnalysisInputRows { get; private set; } = [];
    public IReadOnlyList<AnalysisModeRow> AnalysisRows { get; private set; } = [];
    public IReadOnlyList<JointCheckRow> AnalysisChecks => AnalysisJoint is null ? [] : MultiChecks;
    public IReadOnlyList<string> AnalysisCheckNotes => AnalysisJoint is null ? [] : MultiCheckNotes;
    public string AnalysisAssessmentSummary => AnalysisJoint is null ? "" : MultiAssessmentSummary;
    public PlotModel? AnalysisInputPlot { get; private set; }
    public PlotModel? AnalysisResultPlot { get; private set; }
    public PlotModel? AnalysisResidualPlot { get; private set; }
    public RelayCommand RunAnalysisCommand { get; private set; } = null!;
    public RelayCommand AutoAnalysisCommand { get; private set; } = null!;
    public RelayCommand PreviewAnalysisCommand { get; private set; } = null!;
    public RelayCommand FullAnalysisRangeCommand { get; private set; } = null!;
    public RelayCommand ResetAnalysisZoomCommand { get; private set; } = null!;
    public RelayCommand ClearAnalysisCommand { get; private set; } = null!;
    public RelayCommand AssessAnalysisCommand { get; private set; } = null!;
    public RelayCommand ExportAnalysisCommand { get; private set; } = null!;
    public RelayCommand OpenSpectralAnalysisCommand { get; private set; } = null!;

    private void InitializeAnalysis()
    {
        analysisSource = MultiSources[0]; analysisMethod = AnalysisMethods[0]; analysisCurve = Curves[0];
        RunAnalysisCommand = new(() => _ = RunAnalysisAsync(), () => CanRunAnalysis);
        AutoAnalysisCommand = new(() => _ = RunAnalysisAsync(automatic: true), () => CanRunAnalysis && IsJointAnalysis);
        PreviewAnalysisCommand = new(() => PreviewAnalysisRange(), () => !IsBusy && HasAnalysisInput);
        FullAnalysisRangeCommand = new(FullAnalysisRange, () => !IsBusy && HasAnalysisInput);
        ResetAnalysisZoomCommand = new(() =>
        {
            singleVerticalViews.Reset();
            foreach (var plot in new[] { AnalysisInputPlot, AnalysisResultPlot, AnalysisResidualPlot, AdvancedStabilityPlot })
            { plot?.ResetAllAxes(); plot?.InvalidatePlot(false); }
        }, () => !IsBusy && HasAnalysisInput);
        ClearAnalysisCommand = new(ClearAnalysisResult, () => !IsBusy && HasAnalysisResult);
        AssessAnalysisCommand = new(() => _ = AssessMultiModeAsync(), () => CanAssessAnalysis);
        ExportAnalysisCommand = new(ExportAnalysisResult, () => !IsBusy && HasAnalysisResult);
        OpenSpectralAnalysisCommand = new(() => { AnalysisSource = MultiSources[1]; SelectedTab = 2; }, () => !IsBusy && HasSpectra);
        InitializeAdvanced(); analysisInitialized = true; RefreshAnalysisState();
    }

    public async Task RunAnalysisAsync(CancellationToken token = default, bool automatic = false)
    {
        if (IsBusy) return;
        if (!CanRunAnalysis) { ErrorMessage = IsAdvancedAnalysis && SingleScanInputError.Length > 0 ? "无法扫描：" + SingleScanInputError
            : "请先准备当前来源的有效频响数据；导入 FRF 拟合仅支持位移/力。"; return; }
        if (automatic && !IsJointAnalysis) { ErrorMessage = "自动推荐当前用于 2—4 阶联合拟合，请先选择多模态。"; return; }
        if (!TryAnalysisBand(out var low, out var high)) return;
        if (IsAdvancedAnalysis) { await ScanAdvancedAsync(token); return; }
        if (IsJointAnalysis)
        {
            MultiSource = AnalysisSource; MultiMinimum = AnalysisMinimum; MultiMaximum = AnalysisMaximum; MultiSeeds = AnalysisSeeds;
            if (automatic) await AssistMultiModeAsync(token); else await FitMultiModeAsync(token);
        }
        else if (AnalysisSource.Kind == MultiModeSource.ImpactSpectra)
        {
            SpectralFitMinimum = AnalysisMinimum; SpectralFitMaximum = AnalysisMaximum;
            await FitSpectraAsync(token);
        }
        else await FitImportedBandAsync(low, high, token);
    }

    private bool TryAnalysisBand(out double low, out double high)
    {
        high = 0;
        if (!double.TryParse(AnalysisMinimum, NumberStyles.Float, CultureInfo.InvariantCulture, out low) ||
            !double.TryParse(AnalysisMaximum, NumberStyles.Float, CultureInfo.InvariantCulture, out high) ||
            !double.IsFinite(low) || !double.IsFinite(high) || low >= high)
        { ErrorMessage = "请输入有效的起止频率，起始频率小于截止频率；小数点用 .。"; return false; }
        return true;
    }

    public bool PreviewAnalysisRange()
    {
        if (IsBusy || !HasAnalysisInput || !TryAnalysisBand(out var low, out var high)) return false;
        if (AnalysisInputRows.Count == 0 || low < AnalysisInputRows[0].FrequencyHz || high > AnalysisInputRows[^1].FrequencyHz ||
            AnalysisInputRows.Count(p => p.FrequencyHz >= low && p.FrequencyHz <= high) < 2)
        { ErrorMessage = "预览频段须在当前输入范围内，且至少包含两个频点。H1 预览不包含零频率。"; return false; }
        analysisPreviewMinimum = low; analysisPreviewMaximum = high; RebuildAnalysisPreview();
        if (AnalysisSource.Kind == MultiModeSource.ImportedFrf)
        {
            StartFrequency = AnalysisMinimum; EndFrequency = AnalysisMaximum; ApplyRange();
        }
        AnalysisPreviewExpanded = true; ErrorMessage = ""; return true;
    }

    private void FullAnalysisRange()
    {
        if (AnalysisInputRows.Count < 2) return;
        AnalysisMinimum = AnalysisInputRows[0].FrequencyHz.ToString("G17", CultureInfo.InvariantCulture);
        AnalysisMaximum = AnalysisInputRows[^1].FrequencyHz.ToString("G17", CultureInfo.InvariantCulture);
        PreviewAnalysisRange();
    }

    private void ClearAnalysisResult()
    {
        if (IsAdvancedAnalysis) { RestoreAdvanced(null); RefreshAnalysisState(); MarkProjectChanged(); }
        else if (IsJointAnalysis) ClearMultiModeCommand.Execute(null);
        else if (AnalysisSource.Kind == MultiModeSource.ImportedFrf) ClearFit();
        else ClearSpectralFitCommand.Execute(null);
        AnalysisPreviewExpanded = true;
    }

    private void ExportAnalysisResult()
    {
        if (HasLocalAnalysisResult) { PrepareLocalAnalysisExport(); return; }
        if (IsAdvancedAnalysis && HasAdvancedReconstruction) { PrepareCurrentDynamicsExport(); return; }
        var source = IsAdvancedAnalysis ? ExportSource.AdvancedModes : IsJointAnalysis ? ExportSource.JointFit : AnalysisSource.Kind == MultiModeSource.ImportedFrf ? ExportSource.ImportedFit : ExportSource.ImpactFit;
        SelectedExportSource = ExportSources.Single(s => s.Kind == source);
        SelectedExportContent = ExportContents.Single(c => c.Kind == (IsAdvancedAnalysis ? HasAdvancedReconstruction ? ExportContent.CurrentParameters : ExportContent.Stability : ExportContent.Parameters));
        SelectedTab = 6;
    }

    // Called only after a successful fit, including callers using the existing backend API.
    private void ShowAnalysisResult(MultiModeSource source, AnalysisFitKind method, bool updateDraft = true)
    {
        if (!analysisInitialized) return;
        analysisSource = MultiSources.Single(s => s.Kind == source); analysisMethod = AnalysisMethods.Single(m => m.Kind == method);
        if (updateDraft)
        {
            var low = IsAdvancedAnalysis ? AdvancedModal!.Options.MinimumHz : AnalysisSingle?.MinimumFrequencyHz ?? AnalysisJoint!.Fit.MinimumFrequencyHz;
            var high = IsAdvancedAnalysis ? AdvancedModal!.Options.MaximumHz : AnalysisSingle?.MaximumFrequencyHz ?? AnalysisJoint!.Fit.MaximumFrequencyHz;
            CurrentAnalysisDraft.Minimum = low.ToString("G17", CultureInfo.InvariantCulture); CurrentAnalysisDraft.Maximum = high.ToString("G17", CultureInfo.InvariantCulture);
            if (AnalysisJoint is { } joint) CurrentAnalysisDraft.Seeds = string.Join(", ", joint.Fit.InitialFrequencies.Select(f => f.ToString("G17", CultureInfo.InvariantCulture)));
        }
        NotifyAnalysisDraft(); RefreshAnalysisInput(); RefreshAnalysisState(); AnalysisPreviewExpanded = false; SelectedTab = 2;
    }

    private void ResetImportedAnalysis()
    {
        if (!analysisInitialized) return;
        foreach (var key in analysisDrafts.Keys.Where(k => k.Source == MultiModeSource.ImportedFrf).ToArray()) analysisDrafts.Remove(key);
        analysisDrafts[(MultiModeSource.ImportedFrf, analysisMethod.Kind)] = new(StartFrequency, EndFrequency);
        analysisSource = MultiSources[0]; NotifyAnalysisDraft(); RefreshAnalysisInput(); RefreshAnalysisState(); AnalysisPreviewExpanded = true;
    }

    private void RestoreAnalysisWorkspace()
    {
        analysisDrafts.Clear();
        analysisCurve = SelectedCurve;
        if (CurrentMeasurement is { } definition && savedSingleNavigation.TryGetValue(definition.Id, out var navigation))
        {
            var source = navigation.Source == MultiModeSource.ImpactSpectra && !HasSpectra ? MultiModeSource.ImportedFrf : navigation.Source;
            analysisSource = MultiSources.Single(s => s.Kind == source);
            analysisMethod = AnalysisMethods.Single(m => (int)m.Kind == navigation.Method);
            if (HasAdvancedScan || AnalysisSingle is not null || AnalysisJoint is not null)
                ShowAnalysisResult(analysisSource.Kind, analysisMethod.Kind);
            else { NotifyAnalysisDraft(); RefreshAnalysisInput(); RefreshAnalysisState(); AnalysisPreviewExpanded = true; }
        }
        else if (AdvancedModal is not null) ShowAnalysisResult(MultiModeSource.ImportedFrf, AnalysisFitKind.Advanced);
        else if (MultiMode is { } joint) ShowAnalysisResult(joint.Source, AnalysisFitKind.Joint);
        else if (SpectralFit is not null) ShowAnalysisResult(MultiModeSource.ImpactSpectra, AnalysisFitKind.Single);
        else if (FitResult is not null) ShowAnalysisResult(MultiModeSource.ImportedFrf, AnalysisFitKind.Single);
        else
        {
            analysisSource = MultiSources[HasData || !HasSpectra ? 0 : 1]; analysisMethod = AnalysisMethods[0];
            NotifyAnalysisDraft(); RefreshAnalysisInput(); RefreshAnalysisState(); AnalysisPreviewExpanded = true;
        }
        Changed(nameof(AnalysisCurve));
    }

    private void NotifyAnalysisDraft()
    {
        foreach (var name in new[] { nameof(AnalysisSource), nameof(AnalysisMethod), nameof(AnalysisMinimum), nameof(AnalysisMaximum), nameof(AnalysisSeeds) }) Changed(name);
    }

    private void RefreshAnalysisInput()
    {
        if (!analysisInitialized) return;
        AnalysisInputRows = AnalysisSource.Kind == MultiModeSource.ImportedFrf
            ? DataRows.Select(p => new AnalysisInputRow(p.FrequencyHz, p.Value)).ToArray()
            : spectra?.Bins.Where(b => b.FrequencyHz > 0).Select(b =>
            {
                var value = b.H1 is { } h ? -h / Math.Pow(2 * Math.PI * b.FrequencyHz, 2) : (Complex?)null;
                return new AnalysisInputRow(b.FrequencyHz, value is { } v && double.IsFinite(v.Magnitude) ? v : null);
            }).ToArray() ?? [];
        var validDraft = double.TryParse(AnalysisMinimum, NumberStyles.Float, CultureInfo.InvariantCulture, out var low)
            && double.IsFinite(low) && low >= (AnalysisInputRows.FirstOrDefault()?.FrequencyHz ?? 0);
        var validHigh = double.TryParse(AnalysisMaximum, NumberStyles.Float, CultureInfo.InvariantCulture, out var high)
            && double.IsFinite(high) && high <= (AnalysisInputRows.LastOrDefault()?.FrequencyHz ?? 0) && high > low;
        analysisPreviewMinimum = validDraft && validHigh ? low : AnalysisInputRows.FirstOrDefault()?.FrequencyHz ?? 0;
        analysisPreviewMaximum = validDraft && validHigh ? high : AnalysisInputRows.LastOrDefault()?.FrequencyHz ?? 0;
        foreach (var name in new[] { nameof(AnalysisInputRows), nameof(AnalysisInputSummary), nameof(AnalysisInputPath), nameof(AnalysisSourceDescription), nameof(AnalysisTableUnit), nameof(HasAnalysisInput) }) Changed(name);
        RebuildAnalysisPreview(); RefreshAnalysisCommands();
    }

    private void RebuildAnalysisPreview()
    {
        AnalysisInputPlot = AnalysisInputRows.Count == 0 ? null : CreateAnalysisPlot("输入频响预览", AnalysisTableUnit, analysisPreviewMinimum, analysisPreviewMaximum,
            AnalysisInputRows.Where(p => p.FrequencyHz >= analysisPreviewMinimum && p.FrequencyHz <= analysisPreviewMaximum), null, false);
        AnalysisPreviewSummary = AnalysisInputPlot is null ? "尚无输入。" : $"当前预览 {analysisPreviewMinimum:G8}—{analysisPreviewMaximum:G8} Hz；编辑频段后点击“预览频段”，拟合按钮直接使用输入框中的频段。";
        Changed(nameof(AnalysisInputPlot)); Changed(nameof(AnalysisPreviewSummary));
    }

    private void RefreshAnalysisCommands()
    {
        if (!analysisInitialized) return;
        RefreshSingleRefinementCommands();
        foreach (var name in new[] { nameof(CanRunAnalysis), nameof(CanAssessAnalysis), nameof(HasAnalysisInput), nameof(AnalysisHelp) }) Changed(name);
        foreach (var command in new[] { RunAnalysisCommand, AutoAnalysisCommand, PreviewAnalysisCommand, FullAnalysisRangeCommand, ResetAnalysisZoomCommand, ClearAnalysisCommand,
            AssessAnalysisCommand, ExportAnalysisCommand, OpenSpectralAnalysisCommand }) command.Refresh();
    }

    private LinkedFrequencyPlots? singleLinkedPlots;
    private readonly ModalVerticalViews singleVerticalViews = new();
    private string? singlePlotIdentity;
    private void RefreshAnalysisState()
    {
        if (!analysisInitialized || IsRestoringAnalysisPresentation) return;
        RefreshLocalAnalysisPresentation();
        var identity = HasAdvancedReconstruction && AdvancedModal is { } advanced
            ? $"{CurrentMeasurement?.Id}:{advanced.SourceFingerprint}:{advanced.Options.MinimumHz:R}:{advanced.Options.MaximumHz:R}"
            : LocalAnalysisSnapshot is { } local ? $"{local.Fingerprint}:{local.MinimumHz:R}:{local.MaximumHz:R}" : null;
        var range = identity is not null && identity == singlePlotIdentity ? singleLinkedPlots?.Range : null;
        singleVerticalViews.BeginUpdate(identity);
        singleLinkedPlots?.Dispose(); singleLinkedPlots = null; singlePlotIdentity = identity;
        Changed(nameof(AnalysisSources));
        if (!HasAnalysisResult) AnalysisPreviewExpanded = true;
        var input = HasAdvancedReconstruction ? AdvancedModal!.Input : AnalysisSingle?.Input ?? AnalysisJoint?.Fit.Input;
        var samples = HasAdvancedReconstruction ? AdvancedModal!.CurrentSamples : AnalysisSingle?.Samples ?? AnalysisJoint?.Fit.Samples;
        var residuals = HasAdvancedReconstruction ? AdvancedModal!.CurrentSamples.Select((s, i) => new FrfSample(s.FrequencyHz, AdvancedModal.Band[i].Value - s.Value)).ToArray() : AnalysisSingle?.ResidualSamples ?? AnalysisJoint?.Fit.ResidualSamples;
        var low = HasAdvancedReconstruction ? AdvancedModal!.Options.MinimumHz : AnalysisSingle?.MinimumFrequencyHz ?? AnalysisJoint?.Fit.MinimumFrequencyHz ?? 0;
        var high = HasAdvancedReconstruction ? AdvancedModal!.Options.MaximumHz : AnalysisSingle?.MaximumFrequencyHz ?? AnalysisJoint?.Fit.MaximumFrequencyHz ?? 0;
        AnalysisResultPlot = input is null ? null : CreateAnalysisPlot("输入与拟合 · " + AnalysisCurve.Label, "m/N", low, high,
            input.Samples.Where(p => p.FrequencyHz >= low && p.FrequencyHz <= high).Select(p => new AnalysisInputRow(p.FrequencyHz, p.Value)), samples, false);
        AnalysisResidualPlot = residuals is null ? null : CreateAnalysisPlot("复数残差的幅值", "m/N", low, high,
            residuals.Select(p => new AnalysisInputRow(p.FrequencyHz, p.Value)), null, true);
        if (LocalAnalysisSnapshot is { } snapshot)
        {
            var mode = SelectedLocalAnalysisMode is { } row ? LocalMode(row) : null;
            AnalysisResultPlot = ModalResultPlots.Create(snapshot, snapshot.Channels[0], AnalysisCurve.Label, mode);
            AnalysisResidualPlot = ModalResultPlots.Create(snapshot, snapshot.Channels[0], AnalysisCurve.Label, mode, residual: true);
        }
        foreach (var name in new[] { nameof(IsJointAnalysis), nameof(HasAnalysisResult), nameof(AnalysisResultSummary), nameof(AnalysisResultProvenance), nameof(AnalysisQuality),
            nameof(AnalysisBackground), nameof(AnalysisOtherResult), nameof(AnalysisChecks), nameof(AnalysisCheckNotes), nameof(AnalysisAssessmentSummary),
            nameof(AnalysisResultPlot), nameof(AnalysisResidualPlot) }) Changed(name);
        AddSingleRefinementCurves();
        UpdatePoleHighlight(false);
        UpdateSingleModeMarkers();
        UpdateLocalAnalysisModeMarkers();
        if (HasAnyReconstruction && AnalysisResultPlot is { } fitPlot && AnalysisResidualPlot is { } residualPlot)
        {
            singleVerticalViews.Attach(CurrentMeasurement!.Id, AnalysisCurve.Label, fitPlot);
            singleVerticalViews.Attach(CurrentMeasurement.Id, "残差幅值", residualPlot);
            singleLinkedPlots = new([fitPlot, residualPlot], low, high);
            if (range is { } r) singleLinkedPlots.SetRange(r.Low, r.High);
        }
        RefreshAdvancedCommands(); RefreshAnalysisCommands();
    }

    private PlotModel CreateAnalysisPlot(string title, string unit, double low, double high, IEnumerable<AnalysisInputRow> input, IReadOnlyList<FrfSample>? fit, bool residual)
    {
        var phase = !residual && AnalysisCurve.Kind == CurveKind.Phase;
        var model = new PlotModel { Title = title, TitleFontSize = 14, DefaultFont = "Microsoft YaHei UI", DefaultFontSize = 12,
            TextColor = OxyColor.Parse("#526278"), TitleColor = OxyColor.Parse("#172B42"),
            PlotAreaBorderColor = OxyColor.Parse("#DCE3EC"), Background = OxyColors.White, Culture = CultureInfo.InvariantCulture };
        model.Axes.Add(new ModalPlotAxis { Position = AxisPosition.Bottom, Title = "频率 (Hz)", Minimum = low, Maximum = high,
            MajorGridlineStyle = LineStyle.Solid, MajorGridlineColor = OxyColor.Parse("#EDF1F7") });
        model.Axes.Add(new ModalPlotAxis { Position = AxisPosition.Left, Title = phase ? "相位 (°)" : $"{(residual ? "|输入 − 拟合|" : AnalysisCurve.Label)} ({unit})",
            MajorGridlineStyle = LineStyle.Solid, MajorGridlineColor = OxyColor.Parse("#EDF1F7") });
        void Add(string name, IEnumerable<AnalysisInputRow> rows, OxyColor color, LineStyle style)
        {
            var line = new LineSeries { Title = name, Color = color, LineStyle = style, StrokeThickness = 1.7 };
            ModalResultPlots.ConfigureTracker(line, residual ? "残差幅值" : AnalysisCurve.Label, unit);
            foreach (var row in rows)
            {
                var value = residual ? row.Magnitude : AnalysisCurve.Kind switch
                { CurveKind.Real => row.Real, CurveKind.Imaginary => row.Imaginary, CurveKind.Phase => row.PhaseDegrees, _ => row.Magnitude };
                line.Points.Add(new(row.FrequencyHz, value ?? double.NaN));
            }
            model.Series.Add(line);
        }
        Add(residual ? "残差" : "输入", input, OxyColor.Parse(residual ? "#8C5718" : "#2458A6"), LineStyle.Solid);
        if (fit is not null)
        {
            model.Legends.Add(new Legend { LegendPosition = LegendPosition.TopRight });
            Add("拟合", fit.Select(p => new AnalysisInputRow(p.FrequencyHz, p.Value)), OxyColor.Parse("#B76816"), LineStyle.Dash);
        }
        return model;
    }
}
