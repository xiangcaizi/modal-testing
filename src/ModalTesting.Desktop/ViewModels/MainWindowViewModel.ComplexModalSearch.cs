using ModalTesting.Core.Models;

namespace ModalTesting.Desktop.ViewModels;
public sealed record ComplexModalSeedOption(ComplexModalSeedSource Kind,string Label);
public sealed record ComplexModalWeightOption(SharedRefinementWeighting Kind,string Label);
public sealed partial class MainWindowViewModel
{
    private static readonly ComplexModalSeedOption[] ComplexSeeds=[new(ComplexModalSeedSource.Original,"原重构"),new(ComplexModalSeedSource.PreviousComplex,"继续上次复数精修")];
    public IReadOnlyList<ComplexModalSeedOption> ComplexSeedSources=>ComplexSeeds.Where(s=>s.Kind==ComplexModalSeedSource.Original||HasSingleRefinement).ToArray();
    public IReadOnlyList<ComplexModalWeightOption> ComplexWeightings {get;}=[new(SharedRefinementWeighting.EqualChannel,"普通最小二乘"),new(SharedRefinementWeighting.H1OutputNoise,"H1 噪声加权")];
    private ComplexModalSeedSource complexSeedSource;
    private SharedRefinementWeighting complexWeighting;
    private string complexDefaultsError="";
    private string complexFrequencyPercent="20",complexMinimumDampingPercent="0.01",complexMaximumDampingPercent="19.9";
    public ComplexModalSeedOption SelectedComplexSeedSource {get=>ComplexSeeds.Single(s=>s.Kind==complexSeedSource);set {if(!IsBusy&&value is not null&&complexSeedSource!=value.Kind&&ComplexSeedSources.Contains(value)){complexSeedSource=value.Kind;Changed(nameof(SelectedComplexSeedSource));EditComplexSearch();}}}
    public ComplexModalWeightOption SelectedComplexWeighting {get=>ComplexWeightings.Single(s=>s.Kind==complexWeighting);set {if(!IsBusy&&value is not null&&ComplexWeightings.Contains(value)){complexWeighting=value.Kind;Changed(nameof(SelectedComplexWeighting));NotifyComplexSearch();}}}
    public string ComplexFrequencyPercent {get=>complexFrequencyPercent;set{if(!IsBusy&&Set(ref complexFrequencyPercent,value))EditComplexSearch();}}
    public string ComplexMinimumDampingPercent {get=>complexMinimumDampingPercent;set{if(!IsBusy&&Set(ref complexMinimumDampingPercent,value))EditComplexSearch();}}
    public string ComplexMaximumDampingPercent {get=>complexMaximumDampingPercent;set{if(!IsBusy&&Set(ref complexMaximumDampingPercent,value))EditComplexSearch();}}
    public IReadOnlyList<RealModalBoundRow> ComplexBoundRows {get;private set;}=[];
    public RelayCommand ApplyComplexDefaultsCommand {get;private set;}=null!;
    public RelayCommand FitComplexModalCommand {get;private set;}=null!;
    private ComplexModalSearchSettings ReadComplexSearch()
    {
        var settings=new ComplexModalSearchSettings(complexSeedSource,ModalSearchInput.Number(complexFrequencyPercent,"默认频率偏移 (%)"),ModalSearchInput.Ratio(complexMinimumDampingPercent,"默认阻尼下限 (%)"),ModalSearchInput.Ratio(complexMaximumDampingPercent,"默认阻尼上限 (%)"),ComplexBoundRows.Select(r=>r.Read()).ToArray());
        settings.Validate(AdvancedModal?.Selected.Select(p=>p.PoleKey).ToArray()??[]);
        if(complexDefaultsError.Length>0)throw new ArgumentException(complexDefaultsError);
        if(!ComplexSeedSources.Any(s=>s.Kind==complexSeedSource))throw new ArgumentException("所选复数初值已不存在。");return settings;
    }
    public string ComplexSearchError {get {if(!HasAdvancedReconstruction)return "";try{ReadComplexSearch();return "";}catch(ArgumentException e){return e.Message;}}}
    public string ComplexRunBlocker=>SingleFitRunBlocker.Length>0?SingleFitRunBlocker:ComplexSearchError.Length>0?ComplexSearchError:
        complexWeighting==SharedRefinementWeighting.H1OutputNoise?(singleNoiseUnavailable.Length>0?singleNoiseUnavailable:!SingleNoiseConfirmed?"请展开并确认 H1 噪声适用条件。":""):"";
    public bool ComplexSettingsPending
    {
        get
        {
            if(AdvancedModal?.Refinement is not { } fit)return false;
            if(fit.Data.Weighting!=complexWeighting)return true;
            try
            {
                var s=ReadComplexSearch();return !SameBounds(s.Bounds,fit.Bounds)||s.SeedSource!=(fit.Data.SearchSettings?.SeedSource??ComplexModalSeedSource.Original)||
                    fit.Data.SearchSettings is { } old&&(!Near(s.FrequencyPercent,old.FrequencyPercent)||!Near(s.MinimumDampingRatio,old.MinimumDampingRatio)||!Near(s.MaximumDampingRatio,old.MaximumDampingRatio));
            }
            catch(ArgumentException){return true;}
        }
    }
    public void ApplyComplexDefaults()
    {
        if(IsBusy||AdvancedModal is not {Selected.Count:>0} b)return;
        try
        {
            var percent=ModalSearchInput.Number(complexFrequencyPercent,"默认频率偏移 (%)");var low=ModalSearchInput.Ratio(complexMinimumDampingPercent,"默认阻尼下限 (%)");var high=ModalSearchInput.Ratio(complexMaximumDampingPercent,"默认阻尼上限 (%)");
            var bounds=ComplexModalSearchSettings.Seeds(b,complexSeedSource).Select(s=>RealModalSearchSettings.DefaultBounds(s,percent,low,high,b.Options.MinimumHz,b.Options.MaximumHz)).ToArray();
            new ComplexModalSearchSettings(complexSeedSource,percent,low,high,bounds).Validate(b.Selected.Select(p=>p.PoleKey).ToArray());
            complexDefaultsError="";SetComplexBounds(bounds);
        }
        catch(ArgumentException e){complexDefaultsError="无法应用默认范围："+e.Message;NotifyComplexSearch();}
    }
    private void SetComplexBounds(IReadOnlyList<RealModalBounds> bounds){ComplexBoundRows=bounds.Select((b,i)=>new RealModalBoundRow(i+1,b,EditComplexSearch)).ToArray();Changed(nameof(ComplexBoundRows));NotifyComplexSearch();}
    private void RestoreComplexSearch()
    {
        complexDefaultsError="";
        var fit=AdvancedModal?.Refinement;var settings=fit?.Data.SearchSettings;
        complexSeedSource=settings?.SeedSource??ComplexModalSeedSource.Original;complexWeighting=fit?.Data.Weighting??SharedRefinementWeighting.EqualChannel;
        var suggested = RealModalSearchSettings.SuggestedDampingRange(AdvancedModal is {Selected.Count:>0} source ? ComplexModalSearchSettings.Seeds(source,complexSeedSource) : []);
        complexFrequencyPercent=RealModalBoundRow.Text(settings?.FrequencyPercent??20);complexMinimumDampingPercent=ModalSearchInput.PercentText(settings?.MinimumDampingRatio??suggested.Low);complexMaximumDampingPercent=ModalSearchInput.PercentText(settings?.MaximumDampingRatio??suggested.High);
        var bounds=fit?.Bounds??(AdvancedModal is {Selected.Count:>0} b?ComplexModalSearchSettings.Seeds(b,complexSeedSource).Select(s=>RealModalSearchSettings.DefaultBounds(s,20,suggested.Low,suggested.High,b.Options.MinimumHz,b.Options.MaximumHz)).ToArray():[]);
        SetComplexBounds(bounds);
        foreach(var name in new[]{nameof(ComplexSeedSources),nameof(SelectedComplexSeedSource),nameof(SelectedComplexWeighting),nameof(ComplexFrequencyPercent),nameof(ComplexMinimumDampingPercent),nameof(ComplexMaximumDampingPercent),nameof(ComplexAppliedBounds),nameof(ComplexCalculationDetails)})Changed(name);
    }
    private void EditComplexSearch() { complexDefaultsError="";NotifyComplexSearch(); }
    private void NotifyComplexSearch()
    {
        foreach(var name in new[]{nameof(ComplexSearchError),nameof(ComplexRunBlocker),nameof(ComplexSettingsPending),nameof(SingleRefinementState),nameof(ComplexSeedSources)})Changed(name);
        FitComplexModalCommand?.Refresh();ApplyComplexDefaultsCommand?.Refresh();RefineSingleEqualCommand?.Refresh();RefineSingleNoiseCommand?.Refresh();
        restoreComplexSettingsCommand?.Refresh();
    }
    public IReadOnlyList<RealModalBoundary> ComplexAppliedBounds=>AdvancedModal?.Refinement?.Boundaries??[];
    public string ComplexCalculationDetails=>AdvancedModal?.Refinement is not { } fit?"":$"{fit.StopDescription} · {fit.Data.Iterations} 次迭代\n"+
        (fit.Data.InitialWeightedError is { } initial?$"本次初值目标误差 {100*initial:G5}% → {100*fit.AfterWeightedError:G5}%\n":"")+string.Join("；",fit.InitializationNotes);
    private void InitializeComplexSearch()
    {
        ApplyComplexDefaultsCommand=new(ApplyComplexDefaults,()=>!IsBusy&&HasAdvancedReconstruction);
        FitComplexModalCommand=new(()=>_ = RefineSingleAsync(complexWeighting),()=>CanRefineSingle&&ComplexRunBlocker.Length==0);
    }
}
