using ModalTesting.Core.Models;

namespace ModalTesting.Desktop.ViewModels;

public sealed record SingleModalResultOption(SingleModalResultKind Kind, string Label);
public sealed partial class MainWindowViewModel
{
    private static readonly SingleModalResultOption[] SingleResultOptions = [new(SingleModalResultKind.Original,"原重构"), new(SingleModalResultKind.ComplexRefinement,"复数精修"), new(SingleModalResultKind.RealModal,"实模态精修")];
    public IReadOnlyList<SingleModalResultOption> SingleModalResults => SingleResultOptions.Where(o => o.Kind == SingleModalResultKind.Original || o.Kind == SingleModalResultKind.ComplexRefinement && HasSingleRefinement || o.Kind == SingleModalResultKind.RealModal && HasRealModal).ToArray();
    public SingleModalResultOption SelectedSingleModalResult
    {
        get => SingleResultOptions.Single(o => o.Kind == (AdvancedModal?.CurrentResult ?? SingleModalResultKind.Original));
        set { if (value is not null && SingleModalResults.Contains(value)) SelectSingleModalResult(value.Kind); }
    }
    public bool SelectSingleModalResult(SingleModalResultKind kind)
    {
        if (IsBusy || AdvancedModal is not { Selected.Count: > 0 } r || !SingleModalResults.Any(o=>o.Kind==kind)) return false;
        if (r.CurrentResult == kind) return true;
        // A display/export choice must not erase pending scan, pole-selection or fit-setting edits.
        AdvancedModal = r.WithCurrentResult(kind, CurrentSignalTransfer);
        Changed(nameof(AdvancedModal));Changed(nameof(AdvancedSummary));
        RefreshAnalysisState(); MarkProjectChanged();
        return true;
    }
    public IReadOnlyList<SingleFrfParameter> CurrentEquivalentParameters => HasAdvancedReconstruction && CurrentMeasurement is { } d
        ? SingleFrfParameters.Calculate(AdvancedModal!, d) : [];
    private SingleFrfParameter? selectedEquivalentParameter;
    public SingleFrfParameter? SelectedEquivalentParameter
    {
        get => CurrentEquivalentParameters.FirstOrDefault(p=>p.Number==selectedEquivalentParameter?.Number) ?? CurrentEquivalentParameters.FirstOrDefault();
        set { selectedEquivalentParameter=value; Changed(nameof(SelectedEquivalentParameter)); Changed(nameof(CurrentEquivalentDetail)); }
    }
    public string CurrentEquivalentDetail => SelectedEquivalentParameter is not { } p ? "" :
        $"模态 {p.Number} · {p.Interpretation} · {p.Status}\n贡献系数 a：{(p.ContributionPerKg is { } a ? a.ToString("G8")+" 1/kg" : "不适用")}；留数：{p.ResidueReal:G8} + j({p.ResidueImaginary:G8}) m/(N·s)";
    public string CurrentFitReview => AdvancedModal is not { } r ? "" : r.CurrentResult switch
    {
        SingleModalResultKind.RealModal => r.RealModal!.NeedsReview ? "实模态精修 · 需复核，可保存导出" : "实模态精修 · 当前拟合条件满足",
        SingleModalResultKind.ComplexRefinement => r.CanAdoptRefinement ? "复数精修 · 当前拟合条件满足" : "复数精修 · 需复核，可保存导出",
        _ => "原重构 · 固定极点的线性拟合"
    };
    private void NotifySingleModalCurrent()
    {
        foreach (var name in new[] { nameof(SingleModalResults),nameof(SelectedSingleModalResult),nameof(CurrentEquivalentParameters),nameof(SelectedEquivalentParameter),nameof(CurrentEquivalentDetail),nameof(CurrentFitReview) }) Changed(name);
    }
}
