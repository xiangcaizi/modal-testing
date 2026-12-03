using ModalTesting.Storage.Exports;

namespace ModalTesting.Desktop.ViewModels;

public sealed record DynamicsResultOption(DynamicsResultSelection Kind, string Label);
public sealed partial class MainWindowViewModel
{
    private static readonly DynamicsResultOption OriginalDynamics = new(DynamicsResultSelection.Original, "原重构");
    private static readonly DynamicsResultOption RefinedDynamics = new(DynamicsResultSelection.Refinement, "复数精修");
    private static readonly DynamicsResultOption RealDynamics = new(DynamicsResultSelection.RealModal, "实模态精修");
    private static readonly ExportContentOption[] DynamicsContents = [new(ExportContent.DynamicsParameters, "模态参数"),
        new(ExportContent.DynamicsComparison, "频响曲线")];
    private DynamicsResultOption dynamicsResult = OriginalDynamics;
    private bool showExportDiagnostics;
    private bool englishDynamicsTable;
    public bool EnglishDynamicsTable { get => englishDynamicsTable; set { if (!IsBusy && Set(ref englishDynamicsTable, value)) Changed(nameof(ExportSummary)); } }
    public bool ShowDynamicsTableLanguage => (IsDynamicsExport || IsMatrixDynamicsExport || IsCommonCurrentExport) && exportContent.Kind != ExportContent.DynamicsPackage;
    public IReadOnlyList<DynamicsResultOption> DynamicsResults => new[] { OriginalDynamics, RefinedDynamics, RealDynamics }
        .Where(r=>r.Kind==DynamicsResultSelection.Original || r.Kind==DynamicsResultSelection.Refinement && HasSingleRefinement || r.Kind==DynamicsResultSelection.RealModal && HasRealModal).ToArray();
    public DynamicsResultOption SelectedDynamicsResult
    {
        get => dynamicsResult;
        set
        {
            if (!IsBusy && value is not null && DynamicsResults.Contains(value) && Set(ref dynamicsResult, value))
            {
                var content=exportContent.Kind;
                SelectSingleModalResult(ToSingleResult(value.Kind));
                if(content is ExportContent.DynamicsParameters or ExportContent.DynamicsComparison && ExportContents.FirstOrDefault(c=>c.Kind==content) is { } option) SelectedExportContent=option;
                NotifyDynamicsExport();
            }
        }
    }
    public DynamicsResultSelection? SelectedDynamicsResultKind
    {
        get => SelectedDynamicsResult.Kind;
        set { if (DynamicsResults.FirstOrDefault(r => r.Kind == value) is { } result) SelectedDynamicsResult = result; }
    }
    public bool ShowExportDiagnostics
    {
        get => showExportDiagnostics;
        set { if (!IsBusy && Set(ref showExportDiagnostics, value)) RefreshExportState(); }
    }
    public bool CanShowExportDiagnostics => exportSource?.Kind == ExportSource.AdvancedModes && HasAdvancedReconstruction || exportSource?.Kind is ExportSource.AdvancedSharedModes or ExportSource.PolyreferenceModes && CommonExportSnapshot is not null;
    public bool IsDynamicsExport => exportSource?.Kind == ExportSource.AdvancedModes &&
        exportContent.Kind is ExportContent.DynamicsParameters or ExportContent.DynamicsComparison or ExportContent.DynamicsPackage;
    public bool ShowStandardExportOptions => !IsDynamicsExport && !IsMatrixDynamicsExport && !IsCommonCurrentExport;
    private DynamicsModelExport? SelectedDynamicsModel => IsDynamicsExport && CurrentMeasurement is not null && AdvancedModal is { Selected.Count: > 0 } &&
        (dynamicsResult.Kind == DynamicsResultSelection.Original || dynamicsResult.Kind==DynamicsResultSelection.Refinement && AdvancedModal.Refinement is not null || dynamicsResult.Kind==DynamicsResultSelection.RealModal && HasRealModal)
        ? new(CaptureProject().SelectedMeasurement, dynamicsResult.Kind) : null;
    public string DynamicsExportStatus => SelectedDynamicsModel is not { } d ? "" :
        d.RealFit is { } real ? "实模态 · "+(real.NeedsReview?"需复核，可导出":"当前拟合条件满足") : dynamicsResult.Kind == DynamicsResultSelection.Original ? "原识别结果" : d.AdoptionEligible == true ? "本次复数精修 · 满足采用条件" : "本次复数精修 · 需复核，可导出";
    public string DynamicsMassNotice => SelectedDynamicsModel is not { } d ? "请选择已有结果。" :
        $"等效参数可输出 {d.EquivalentParameters.Count(p=>p.MassKg is not null)}/{d.Modes.Count} 个模态；" +
        string.Join("；",d.EquivalentParameters.Select(p=>p.Interpretation).Distinct()) + "。";
    public string DynamicsExportReview => SelectedDynamicsModel is { } d ? string.Join("\n", new[] { d.ReviewReason }.Concat(d.ReviewDetails).Distinct()) : "";
    private string DynamicsExportSummary
    {
        get
        {
            if (SelectedDynamicsModel is not { } d) return "请选择已有的识别结果。";
            var content = exportContent.Kind == ExportContent.DynamicsComparison ? "实测与拟合的实部、虚部、幅值、相位及残差（m/N）。" :
                "频率、阻尼比、带符号贡献系数、等效 m/c/k、极点留数及残余项；逐阶附参数含义与换算状态。";
            return $"{d.Definition.Name} · {d.Modes.Count} 个模态 · {d.MinimumHz:G6}—{d.MaximumHz:G6} Hz\n{content}\n" + (EnglishDynamicsTable ? "英文列名。" : "中文表格，SI 单位。");
        }
    }
    private void NotifyDynamicsExport()
    {
        foreach (var name in new[] { nameof(DynamicsResults), nameof(SelectedDynamicsResult), nameof(SelectedDynamicsResultKind), nameof(CanShowExportDiagnostics), nameof(IsDynamicsExport), nameof(IsMatrixDynamicsExport), nameof(IsCommonCurrentExport), nameof(CommonExportResults), nameof(SelectedCommonExportResult), nameof(SelectedCommonExportResultKind),
            nameof(ShowStandardExportOptions), nameof(ShowDynamicsTableLanguage), nameof(DynamicsMassNotice), nameof(DynamicsExportStatus), nameof(DynamicsExportReview), nameof(ExportSummary), nameof(SuggestedExportName) }) Changed(name);
    }
    public bool PrepareDynamicsExport(bool refined, bool package = false)
    {
        if (IsBusy || !HasAdvancedReconstruction || refined && !HasSingleRefinement) return false;
        SelectedExportSource = ExportSources.Single(s => s.Kind == ExportSource.AdvancedModes);
        ShowExportDiagnostics = false;
        SelectedExportContent = ExportContents.Single(c => c.Kind == ExportContent.DynamicsParameters);
        SelectedDynamicsResult = refined ? RefinedDynamics : OriginalDynamics;
        SelectedTab = 6;
        return true;
    }
    public bool PrepareCurrentDynamicsExport()
    {
        if (IsBusy || !HasAdvancedReconstruction) return false;
        var kind = AdvancedModal!.CurrentResult;
        SelectedExportSource = ExportSources.Single(s=>s.Kind==ExportSource.AdvancedModes);
        ShowExportDiagnostics=false;
        SelectedExportContent=ExportContents.Single(c=>c.Kind==ExportContent.DynamicsParameters);
        SelectedDynamicsResult=ResultOption(kind);
        SelectedTab=6;
        return true;
    }
    private static ModalTesting.Core.Models.SingleModalResultKind ToSingleResult(DynamicsResultSelection kind) => kind switch
    { DynamicsResultSelection.RealModal => ModalTesting.Core.Models.SingleModalResultKind.RealModal, DynamicsResultSelection.Refinement => ModalTesting.Core.Models.SingleModalResultKind.ComplexRefinement, _ => ModalTesting.Core.Models.SingleModalResultKind.Original };
    private static DynamicsResultOption ResultOption(ModalTesting.Core.Models.SingleModalResultKind kind) => kind switch
    { ModalTesting.Core.Models.SingleModalResultKind.RealModal => RealDynamics, ModalTesting.Core.Models.SingleModalResultKind.ComplexRefinement => RefinedDynamics, _ => OriginalDynamics };
}
