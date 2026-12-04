using ModalTesting.Core.Models;

namespace ModalTesting.Desktop.ViewModels;

public sealed record SingleModalResultOption(SingleModalResultKind Kind, string Label);
public sealed partial class MainWindowViewModel
{
    internal ModalPlotSnapshot? CurrentAnalysisSnapshot
    {
        get
        {
            if (HasLocalAnalysisResult) return LocalAnalysisSnapshot;
            if (!HasAdvancedReconstruction || AdvancedModal is not { } r || CurrentMeasurement is not { } d) return null;
            return new(d.Id + ":" + r.SourceFingerprint + ":" + r.Options.Method, r.Options.MinimumHz, r.Options.MaximumHz, r.ResultOrigin,
                [new(d, CommonModalSnapshot.Point(d.Response), CommonModalSnapshot.Point(d.Excitation), r.Band, r.CurrentSamples, r.CurrentRelativeError,
                    ShowSingleRefinementComparison && CanCompareSingleOriginal ? r.Samples : null)]);
        }
    }
    public bool SingleModalResultsRequested { get; private set; }
    private Guid? requestedResultMeasurement;
    private string? requestedResultFingerprint;
    public bool ConsumeSingleModalResultsRequest()
    {
        var requested=SingleModalResultsRequested && HasAdvancedReconstruction && requestedResultMeasurement==CurrentMeasurement?.Id && requestedResultFingerprint==AdvancedModal?.SourceFingerprint;
        SingleModalResultsRequested=false;return requested;
    }
    private void RequestSingleModalResults()
    {
        requestedResultMeasurement=CurrentMeasurement?.Id;requestedResultFingerprint=AdvancedModal?.SourceFingerprint;
        SingleModalResultsRequested=true;Changed(nameof(SingleModalResultsRequested));
    }
    private static readonly SingleModalResultOption[] SingleResultOptions = [new(SingleModalResultKind.Original,"原重构"), new(SingleModalResultKind.ComplexRefinement,"复数精修"), new(SingleModalResultKind.RealModal,"实模态精修")];
    public IReadOnlyList<SingleModalResultOption> SingleModalResults => !HasAdvancedReconstruction ? [] : SingleResultOptions.Where(o => o.Kind == SingleModalResultKind.Original || o.Kind == SingleModalResultKind.ComplexRefinement && HasSingleRefinement || o.Kind == SingleModalResultKind.RealModal && HasRealModal).ToArray();
    public SingleModalResultOption SelectedSingleModalResult
    {
        get => SingleResultOptions.Single(o => o.Kind == (AdvancedModal?.CurrentResult ?? SingleModalResultKind.Original));
        set { if (value is not null && SingleModalResults.Contains(value)) SelectSingleModalResult(value.Kind); }
    }
    public SingleModalResultKind? SelectedSingleModalResultKind
    {
        get => HasAdvancedReconstruction ? AdvancedModal!.CurrentResult : null;
        set { if (value is { } kind) SelectSingleModalResult(kind); }
    }
    public bool CanCompareSingleOriginal => HasAdvancedReconstruction && AdvancedModal!.CurrentResult != SingleModalResultKind.Original;
    public bool SelectSingleModalResult(SingleModalResultKind kind)
    {
        if (IsBusy || AdvancedModal is not { Selected.Count: > 0 } r || !SingleModalResults.Any(o=>o.Kind==kind)) return false;
        if (r.CurrentResult == kind) return true;
        // A display/export choice must not erase pending scan, pole-selection or fit-setting edits.
        AdvancedModal = r.WithCurrentResult(kind, CurrentSignalTransfer);
        Changed(nameof(AdvancedModal));Changed(nameof(AdvancedSummary));
        RefreshAnalysisState(); RefreshExportState(preserveContent: true); MarkProjectChanged();
        return true;
    }
    public IReadOnlyList<SingleFrfParameter> CurrentEquivalentParameters => HasAdvancedReconstruction && CurrentMeasurement is { } d
        ? SingleFrfParameters.Calculate(AdvancedModal!, d) : [];
    private readonly ModalModeFocus singleModeFocus = new();
    private object? SingleModeScope => HasAdvancedReconstruction && AdvancedModal is { } r
        ? (CurrentMeasurement?.Id, r.SourceFingerprint, r.Options.Method, r.Options.MinimumHz, r.Options.MaximumHz) : null;
    public string? SelectedEquivalentPoleKey
    {
        get => singleModeFocus.Resolve(SingleModeScope, CurrentModalParameters.Select(p => p.PoleKey));
        set
        {
            if (!singleModeFocus.Select(SingleModeScope, CurrentModalParameters.Select(p => p.PoleKey), value)) return;
            UpdateSingleModeMarkers();
            Changed(nameof(SelectedEquivalentPoleKey)); Changed(nameof(SelectedEquivalentParameter)); Changed(nameof(CurrentEquivalentDetail));
        }
    }
    public SingleFrfParameter? SelectedEquivalentParameter
    {
        get
        {
            var key = SelectedEquivalentPoleKey;
            var number = CurrentModalParameters.FirstOrDefault(m => m.PoleKey == key)?.Number;
            return CurrentEquivalentParameters.FirstOrDefault(p => p.Number == number);
        }
        set
        {
            if (value is not null && CurrentEquivalentParameters.Contains(value))
                SelectedEquivalentPoleKey = CurrentModalParameters.Single(p => p.Number == value.Number).PoleKey;
        }
    }
    public string CurrentEquivalentDetail => SelectedEquivalentParameter is not { } p ? "" :
        $"模态 {p.Number} · {p.Interpretation} · {p.Status}\n贡献系数 a：{(p.ContributionPerKg is { } a ? a.ToString("G8")+" 1/kg" : "不适用")}；留数：{p.ResidueReal:G8} + j({p.ResidueImaginary:G8}) m/(N·s)"+CurrentEquivalentBounds;
    private string CurrentEquivalentBounds
    {
        get
        {
            if(SelectedEquivalentParameter is not { } p||AdvancedModal is not { } r)return "";
            var bounds=r.CurrentResult==SingleModalResultKind.RealModal?r.RealModal?.Boundaries:r.CurrentResult==SingleModalResultKind.ComplexRefinement?r.Refinement?.Boundaries:null;
            if(bounds?.ElementAtOrDefault(p.Number-1) is not { } bound)return "";
            var stop=r.CurrentResult==SingleModalResultKind.RealModal?r.RealModal!.StopDescription:r.Refinement!.StopDescription;
            var iterations=r.CurrentResult==SingleModalResultKind.RealModal?r.RealModal!.Data.Iterations:r.Refinement!.Data.Iterations;
            return $"\n{bound.Summary}；实际范围：频率 {bound.FrequencyRange}，阻尼 {bound.DampingRange}\n{stop} · {iterations} 次迭代";
        }
    }
    public string CurrentFitReview => AdvancedModal is not { } r ? "" : r.CurrentResult switch
    {
        SingleModalResultKind.RealModal => "实模态精修 · "+(r.RealModal!.NeedsReview ? "需复核，可保存导出" : "当前拟合条件满足"),
        SingleModalResultKind.ComplexRefinement => r.CanAdoptRefinement ? "复数精修 · 当前拟合条件满足" : "复数精修 · 需复核，可保存导出",
        _ => "原重构 · 固定极点的线性拟合"
    };
    public string CurrentBoundaryWarning
    {
        get
        {
            if(AdvancedModal is not { } r)return "";
            var bounds=r.CurrentResult switch
            {
                SingleModalResultKind.RealModal=>r.RealModal?.Boundaries,
                SingleModalResultKind.ComplexRefinement=>r.Refinement?.Boundaries,
                _=>null
            };
            return string.Join("；",(bounds??[]).Where(b=>b.TouchesBoundary).Select(b=>
                $"第 {b.Number} 阶："+string.Join("，",new[]{
                    Describe("频率",b.FrequencyState,b.FrequencyHz,"Hz"),
                    Describe("阻尼",b.DampingState,100*b.DampingRatio,"%")}.Where(s=>s.Length>0))));
        }
    }
    private static string Describe(string parameter,ModalBoundState state,double value,string unit)=>state switch
    {
        ModalBoundState.Lower=>$"{parameter}达到下限 {value:G7} {unit}",
        ModalBoundState.Upper=>$"{parameter}达到上限 {value:G7} {unit}",
        _=>""
    };
    private void NotifySingleModalCurrent()
    {
        foreach (var name in new[] { nameof(SingleModalResults),nameof(SelectedSingleModalResult),nameof(SelectedSingleModalResultKind),nameof(CanCompareSingleOriginal),nameof(CurrentEquivalentParameters),nameof(SelectedEquivalentPoleKey),nameof(SelectedEquivalentParameter),nameof(CurrentEquivalentDetail),nameof(CurrentFitReview),nameof(CurrentBoundaryWarning) }) Changed(name);
    }

    private void UpdateSingleModeMarkers()
    {
        var m = SelectedEquivalentParameter;
        ModalPlotMode? mode = m is null ? null : new(m.Number, SelectedEquivalentPoleKey!, m.FrequencyHz, m.DampingRatio);
        foreach (var plot in new[] { AnalysisResultPlot, AnalysisResidualPlot })
            if (plot is not null) ModalResultPlots.MarkMode(plot, mode);
    }
}
