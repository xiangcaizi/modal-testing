using ModalTesting.Storage.Exports;

namespace ModalTesting.Desktop.ViewModels;

public sealed record DynamicsResultOption(DynamicsResultSelection Kind, string Label);
public sealed partial class MainWindowViewModel
{
    private static readonly DynamicsResultOption OriginalDynamics = new(DynamicsResultSelection.Original, "原识别结果");
    private static readonly DynamicsResultOption RefinedDynamics = new(DynamicsResultSelection.Refinement, "本次精修结果");
    private static readonly DynamicsResultOption RealDynamics = new(DynamicsResultSelection.RealModal, "实模态 · 质量、阻尼、刚度");
    private static readonly ExportContentOption[] DynamicsContents = [new(ExportContent.DynamicsParameters, "模态参数"),
        new(ExportContent.DynamicsComparison, "实测与拟合频响"), new(ExportContent.DynamicsPackage, "MATLAB / Python 模型包")];
    private DynamicsResultOption dynamicsResult = OriginalDynamics;
    private bool showExportDiagnostics;
    public IReadOnlyList<DynamicsResultOption> DynamicsResults => new[] { OriginalDynamics, RefinedDynamics, RealDynamics }
        .Where(r=>r.Kind==DynamicsResultSelection.Original || r.Kind==DynamicsResultSelection.Refinement && HasSingleRefinement || r.Kind==DynamicsResultSelection.RealModal && HasRealModal).ToArray();
    public DynamicsResultOption SelectedDynamicsResult
    {
        get => dynamicsResult;
        set { if (!IsBusy && value is not null && DynamicsResults.Contains(value) && Set(ref dynamicsResult, value)) NotifyDynamicsExport(); }
    }
    public bool ShowExportDiagnostics
    {
        get => showExportDiagnostics;
        set { if (!IsBusy && Set(ref showExportDiagnostics, value)) RefreshExportState(); }
    }
    public bool CanShowExportDiagnostics => exportSource?.Kind == ExportSource.AdvancedModes && HasAdvancedReconstruction;
    public bool IsDynamicsExport => exportSource?.Kind == ExportSource.AdvancedModes &&
        exportContent.Kind is ExportContent.DynamicsParameters or ExportContent.DynamicsComparison or ExportContent.DynamicsPackage;
    public bool ShowStandardExportOptions => !IsDynamicsExport;
    private DynamicsModelExport? SelectedDynamicsModel => IsDynamicsExport && CurrentMeasurement is not null && AdvancedModal is { Selected.Count: > 0 } &&
        (dynamicsResult.Kind == DynamicsResultSelection.Original || dynamicsResult.Kind==DynamicsResultSelection.Refinement && AdvancedModal.Refinement is not null || dynamicsResult.Kind==DynamicsResultSelection.RealModal && HasRealModal)
        ? new(CaptureProject().SelectedMeasurement, dynamicsResult.Kind) : null;
    public string DynamicsExportStatus => SelectedDynamicsModel is not { } d ? "" :
        d.RealFit is { } real ? "实模态 · "+(real.NeedsReview?"需复核，可导出":"当前拟合条件满足") : dynamicsResult.Kind == DynamicsResultSelection.Original ? "原识别结果" : d.AdoptionEligible == true ? "本次精修 · 满足采用条件" : "本次精修 · 需复核，可导出";
    public string DynamicsExportReview => SelectedDynamicsModel is { } d ? string.Join("\n", new[] { d.ReviewReason }.Concat(d.ReviewDetails).Distinct()) : "";
    private string DynamicsExportSummary
    {
        get
        {
            if (SelectedDynamicsModel is not { } d) return "请选择已有的识别结果。";
            if (d.RealFit is { } real) return $"{d.Definition.Name} · {d.Modes.Count} 个实模态 · {d.MinimumHz:G6}—{d.MaximumHz:G6} Hz\n"+
                "输出质量 kg、阻尼系数 N·s/m、刚度 N/m、频率 Hz、阻尼比及输入/响应参与系数。\n"+real.Interpretation;
            var physical = d.Modes.Count(m => m.EffectiveMassKg is not null);
            var content = exportContent.Kind == ExportContent.DynamicsPackage ? "包含参数、复数频响、来源与复核信息，以及 MATLAB / Python 重构示例。" :
                exportContent.Kind == ExportContent.DynamicsComparison ? "实测与所选结果的实部、虚部、幅值、相位和残差；位移/力单位 m/N。" :
                "频率 Hz · 阻尼比（0.02 = 2%）· 复数留数 m/(N·s)。";
            return $"{d.Definition.Name} · {d.Modes.Count} 个模态 · {d.MinimumHz:G6}—{d.MaximumHz:G6} Hz\n{content}\n" +
                $"等效质量、刚度、阻尼系数：{physical}/{d.Modes.Count} 个模态满足换算条件；其余留空，原因随结果输出。";
        }
    }
    private void NotifyDynamicsExport()
    {
        foreach (var name in new[] { nameof(DynamicsResults), nameof(SelectedDynamicsResult), nameof(CanShowExportDiagnostics), nameof(IsDynamicsExport),
            nameof(ShowStandardExportOptions), nameof(DynamicsExportStatus), nameof(DynamicsExportReview), nameof(ExportSummary), nameof(SuggestedExportName) }) Changed(name);
    }
    public bool PrepareDynamicsExport(bool refined, bool package = false)
    {
        if (IsBusy || !HasAdvancedReconstruction || refined && !HasSingleRefinement) return false;
        SelectedExportSource = ExportSources.Single(s => s.Kind == ExportSource.AdvancedModes);
        ShowExportDiagnostics = false;
        SelectedExportContent = ExportContents.Single(c => c.Kind == (package ? ExportContent.DynamicsPackage : ExportContent.DynamicsParameters));
        SelectedDynamicsResult = refined ? RefinedDynamics : OriginalDynamics;
        SelectedTab = 6;
        return true;
    }
}
