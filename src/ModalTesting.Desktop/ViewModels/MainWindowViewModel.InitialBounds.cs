using ModalTesting.Core.Models;

namespace ModalTesting.Desktop.ViewModels;

public sealed partial class MainWindowViewModel
{
    private LocalModalSearchSettings? sharedLocalSearch;
    public bool IsLocalAnalysis => !IsAdvancedAnalysis;
    public string LocalBoundsSummary => CurrentAnalysisDraft.SearchSettings is null ? "默认范围 · 可逐阶调整" :
        IsJointAnalysis ? "已自定义范围；请使用初值拟合。恢复默认范围后可自动推荐。" : "已自定义范围";
    public string SharedLocalBoundsSummary => sharedLocalSearch is null ? "默认范围 · 可逐阶调整" : "已自定义范围";
    public string LocalAnalysisInputError { get; private set; } = "";
    private bool HasAutomaticLocalInput => IsJointAnalysis && HasAnalysisInput && CurrentAnalysisDraft.SearchSettings is null && LocalInputError(automatic: true).Length == 0;
    public bool CanAutoAnalysis => !IsBusy && HasAutomaticLocalInput;
    public string AnalysisInputFeedback => IsAdvancedAnalysis ? SingleScanInputError : LocalAnalysisInputError.Length == 0 ? "" :
        HasAutomaticLocalInput ? $"使用初值拟合：{LocalAnalysisInputError} 也可直接自动推荐。" : LocalAnalysisInputError;
    public bool AnalysisInputFeedbackIsBlocking => AnalysisInputFeedback.Length > 0 && (IsAdvancedAnalysis || !HasAutomaticLocalInput);
    private void RefreshAnalysisInputFeedback()
    { Changed(nameof(AnalysisInputFeedback)); Changed(nameof(AnalysisInputFeedbackIsBlocking)); }

    private (double Low, double High, double[]? Seeds) ReadLocalInputs(bool automatic = false)
    {
        var low = ModalScanInput.Number(AnalysisMinimum, "起始频率");
        var high = ModalScanInput.Number(AnalysisMaximum, "截止频率");
        if (low <= 0 || high <= low) throw new ArgumentException("拟合频段须为正且递增。");
        var input = AnalysisSource.Kind == MultiModeSource.ImportedFrf ? Data ?? throw new ArgumentException("请先准备频响。")
            : new SpectralFitInput(spectra ?? throw new ArgumentException("请先计算 H1。"), low, high).Response;
        if (AnalysisSource.Kind == MultiModeSource.ImpactSpectra) { low = input.MinimumFrequencyHz; high = input.MaximumFrequencyHz; }
        if (input.SourceUnit.Quantity != Core.Units.FrfQuantity.DisplacementPerForce || low < input.MinimumFrequencyHz || high > input.MaximumFrequencyHz)
            throw new ArgumentException("拟合需要位移/力频响，频段须位于当前输入范围内。");
        var points = input.Samples.Where(p => p.FrequencyHz >= low && p.FrequencyHz <= high).ToArray();
        var seeds = IsJointAnalysis && !automatic ? ParseLocalSeeds(AnalysisSeeds) : null;
        var required = IsJointAnalysis ? 12 * (seeds?.Length ?? 2) : 12;
        if (points.Length < required || points.Length > 20000) throw new ArgumentException($"当前拟合需要 {required}—20000 个频点，已选 {points.Length} 点。");
        if (seeds is not null) _ = MultiModeFitResult.SelectBand(input, low, high, seeds);
        return (points[0].FrequencyHz, points[^1].FrequencyHz, seeds);
    }
    private static double[] ParseLocalSeeds(string text) => text.Split([',', '，', ';', '；', ' ', '\t'], StringSplitOptions.RemoveEmptyEntries)
        .Select((s, i) => ModalScanInput.Number(s, $"第 {i + 1} 个初始频率")).ToArray();
    private string LocalInputError(bool automatic = false)
    {
        if (IsAdvancedAnalysis || !HasAnalysisInput) return "";
        try
        {
            var input = ReadLocalInputs(automatic);
            if (!automatic) CurrentAnalysisDraft.SearchSettings?.Validate(input.Low, input.High, input.Seeds);
            return "";
        }
        catch (ArgumentException e) { return e.Message; }
    }
    private void RefreshLocalInitialInput()
    {
        LocalAnalysisInputError = LocalInputError();
        RefreshAnalysisInputFeedback();
        RefreshLocalFitDraftState();
        foreach (var n in new[] { nameof(IsLocalAnalysis), nameof(LocalAnalysisInputError), nameof(CanAutoAnalysis), nameof(LocalBoundsSummary), nameof(SharedLocalBoundsSummary) }) Changed(n);
    }
    public LocalModalBoundsModel? CreateLocalBoundsEditor(bool common)
    {
        if (IsBusy) return null;
        try
        {
            if (common)
            {
                var input = CreateSharedLocalInput(measurements, includeSearch: false);
                return new(input.Channels[0].Samples[0].FrequencyHz, input.Channels[0].Samples[^1].FrequencyHz, input.InitialFrequencies, sharedLocalSearch);
            }
            if (IsAdvancedAnalysis) return null;
            var local = ReadLocalInputs();
            return new(local.Low, local.High, local.Seeds, CurrentAnalysisDraft.SearchSettings);
        }
        catch (ArgumentException e) { ErrorMessage = "无法设置参数范围：" + e.Message; return null; }
    }
    public void ApplyLocalBounds(LocalModalBoundsModel editor, bool common)
    {
        if (IsBusy) return;
        if (common) { sharedLocalSearch = editor.ReadOverride(); RefreshSharedLocalInput(); Changed(nameof(SharedLocalBoundsSummary)); }
        else { CurrentAnalysisDraft.SearchSettings = editor.ReadOverride(); RefreshAnalysisCommands(); }
    }
    public void ResetLocalBounds(bool common)
    {
        if (IsBusy) return;
        if (common) { sharedLocalSearch = null; RefreshSharedLocalInput(); Changed(nameof(SharedLocalBoundsSummary)); }
        else { CurrentAnalysisDraft.SearchSettings = null; RefreshAnalysisCommands(); }
    }
}
