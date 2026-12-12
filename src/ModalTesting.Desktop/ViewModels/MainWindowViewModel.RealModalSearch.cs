using System.Collections;
using System.ComponentModel;
using ModalTesting.Core.Models;

namespace ModalTesting.Desktop.ViewModels;

public sealed record RealModalSeedOption(RealModalSeedSource Kind,string Label);
public sealed class RealModalBoundRow : INotifyPropertyChanged, INotifyDataErrorInfo
{
    public event PropertyChangedEventHandler? PropertyChanged;
    public event EventHandler<DataErrorsChangedEventArgs>? ErrorsChanged;
    private static readonly string[] Fields = [nameof(MinimumHz), nameof(MaximumHz), nameof(MinimumDampingPercent), nameof(MaximumDampingPercent)];
    private readonly Action changed;
    private readonly Func<string, string?>? contextError;
    public int Number { get; private set; }
    internal void SetNumber(int value) { Number=value;PropertyChanged?.Invoke(this,new(nameof(Number)));NotifyErrors(); }
    public string PoleKey { get; }
    private string minimumHz,maximumHz,minimumDamping,maximumDamping;
    public RealModalBoundRow(int number,RealModalBounds bounds,Action changed, Func<string, string?>? contextError = null)
    {
        Number=number;PoleKey=bounds.PoleKey;this.changed=changed;this.contextError=contextError;
        minimumHz=Text(bounds.MinimumFrequencyHz);maximumHz=Text(bounds.MaximumFrequencyHz);
        minimumDamping=ModalSearchInput.PercentText(bounds.MinimumDampingRatio);maximumDamping=ModalSearchInput.PercentText(bounds.MaximumDampingRatio);
    }
    public string MinimumHz {get=>minimumHz;set=>Edit(ref minimumHz,value,nameof(MinimumHz));}
    public string MaximumHz {get=>maximumHz;set=>Edit(ref maximumHz,value,nameof(MaximumHz));}
    public string MinimumDampingPercent {get=>minimumDamping;set=>Edit(ref minimumDamping,value,nameof(MinimumDampingPercent));}
    public string MaximumDampingPercent {get=>maximumDamping;set=>Edit(ref maximumDamping,value,nameof(MaximumDampingPercent));}
    private void Edit(ref string field,string value,string name) {if(field==value)return;field=value;PropertyChanged?.Invoke(this,new(name));NotifyErrors();changed();}
    public bool HasErrors => Fields.Any(property => FieldError(property) is not null);
    // Entity-level errors would mark every bound; expose errors only for their own fields.
    public IEnumerable GetErrors(string? propertyName) => string.IsNullOrEmpty(propertyName)
        ? Array.Empty<string>()
        : FieldError(propertyName) is { } error ? new[] { error } : Array.Empty<string>();
    private void NotifyErrors()
    {
        // Editing either end can invalidate or repair the pair. Do not rewrite the user's text.
        foreach (var field in Fields) ErrorsChanged?.Invoke(this, new(field));
        PropertyChanged?.Invoke(this, new(nameof(HasErrors)));
    }
    internal void RefreshContextErrors() => NotifyErrors();
    private string? FieldError(string field) => BasicFieldError(field) ?? contextError?.Invoke(field);
    private string? BasicFieldError(string field)
    {
        if (!Fields.Contains(field)) return null;
        var frequency = field is nameof(MinimumHz) or nameof(MaximumHz);
        var lower = field is nameof(MinimumHz) or nameof(MinimumDampingPercent);
        var label = frequency ? lower ? "频率下限 (Hz)" : "频率上限 (Hz)" : lower ? "阻尼下限 (%)" : "阻尼上限 (%)";
        var text = frequency ? lower ? MinimumHz : MaximumHz : lower ? MinimumDampingPercent : MaximumDampingPercent;
        var other = frequency ? lower ? MaximumHz : MinimumHz : lower ? MaximumDampingPercent : MinimumDampingPercent;
        double Parse(string value) => frequency ? ModalSearchInput.Number(value, label) : ModalSearchInput.Ratio(value, label);
        RealModalBounds Pair(double low, double high) => frequency ? new(PoleKey, low, high, .01, .02) : new(PoleKey, 1, 2, low, high);
        try
        {
            var value = Parse(text);
            // Use the same domain validation as Read(), including finite and logarithmic-range checks.
            Pair(value, value).Validate();
            double partner;
            try { partner = Parse(other); Pair(partner, partner).Validate(); }
            catch (ArgumentException) { return null; } // Only the malformed endpoint is marked.
            Pair(lower ? value : partner, lower ? partner : value).Validate();
            return null;
        }
        catch (ArgumentException e) { return $"第 {Number} 阶 · {label}：{e.Message}"; }
    }
    public RealModalBounds Read()
    {
        try
        {
            var b=new RealModalBounds(PoleKey,ModalSearchInput.Number(MinimumHz,"频率下限 (Hz)"),ModalSearchInput.Number(MaximumHz,"频率上限 (Hz)"),
                ModalSearchInput.Ratio(MinimumDampingPercent,"阻尼下限 (%)"),ModalSearchInput.Ratio(MaximumDampingPercent,"阻尼上限 (%)"));
            b.Validate();return b;
        }
        catch(ArgumentException e) {throw new ArgumentException($"第 {Number} 阶：{e.Message}");}
    }
    internal static string Text(double n)=>ModalSearchInput.Text(n);
}

public sealed partial class MainWindowViewModel
{
    private static readonly RealModalSeedOption[] RealSeedOptions=[new(RealModalSeedSource.Original,"原重构"),new(RealModalSeedSource.ComplexRefinement,"复数精修"),new(RealModalSeedSource.PreviousRealModal,"继续上次实模态精修")];
    private RealModalSeedSource realSeedSource;
    private string realDefaultsError="";
    private string realFrequencyPercent="20",realMinimumDampingPercent="0.01",realMaximumDampingPercent="19.9";
    public IReadOnlyList<RealModalSeedOption> RealModalSeedSources=>RealSeedOptions.Where(o=>o.Kind==RealModalSeedSource.Original||o.Kind==RealModalSeedSource.ComplexRefinement&&HasSingleRefinement||o.Kind==RealModalSeedSource.PreviousRealModal&&HasRealModal).ToArray();
    public RealModalSeedOption SelectedRealModalSeedSource
    {
        get=>RealSeedOptions.Single(o=>o.Kind==realSeedSource);
        set {if(!IsBusy&&value is not null&&realSeedSource!=value.Kind&&RealModalSeedSources.Contains(value)){realSeedSource=value.Kind;Changed(nameof(SelectedRealModalSeedSource));Changed(nameof(RealModalUseRefinementSeed));EditRealSearch();}}
    }
    public string RealFrequencyPercent {get=>realFrequencyPercent;set {if(!IsBusy&&Set(ref realFrequencyPercent,value))EditRealSearch();}}
    public string RealMinimumDampingPercent {get=>realMinimumDampingPercent;set {if(!IsBusy&&Set(ref realMinimumDampingPercent,value))EditRealSearch();}}
    public string RealMaximumDampingPercent {get=>realMaximumDampingPercent;set {if(!IsBusy&&Set(ref realMaximumDampingPercent,value))EditRealSearch();}}
    public IReadOnlyList<RealModalBoundRow> RealModalBoundRows {get;private set;}=[];
    public RelayCommand ApplyRealModalDefaultsCommand {get;private set;}=null!;
    private RealModalSearchSettings ReadRealSearch()
    {
        var settings=new RealModalSearchSettings(realSeedSource,ModalSearchInput.Number(realFrequencyPercent,"默认频率偏移 (%)"),ModalSearchInput.Ratio(realMinimumDampingPercent,"默认阻尼下限 (%)"),ModalSearchInput.Ratio(realMaximumDampingPercent,"默认阻尼上限 (%)"),RealModalBoundRows.Select(r=>r.Read()).ToArray());
        settings.Validate(AdvancedModal?.Selected.Select(p=>p.PoleKey).ToArray()??[]);
        if(realDefaultsError.Length>0)throw new ArgumentException(realDefaultsError);
        if(!RealModalSeedSources.Any(o=>o.Kind==realSeedSource))throw new ArgumentException("所选初值来源已不存在，请重新选择。");
        return settings;
    }
    public string RealModalSearchError {get {if(!HasAdvancedReconstruction)return "";try{ReadRealSearch();return "";}catch(ArgumentException e){return e.Message;}}}
    public string RealModalRunBlocker=>SingleFitRunBlocker.Length>0?SingleFitRunBlocker:RealModalSearchError;
    public bool RealModalSettingsPending
    {
        get
        {
            if(AdvancedModal?.RealModal is not { } fit)return false;
            if(fit.Data.Basis!=realModalBasis.Kind||fit.Data.ForcePolarity!=(realModalReverseForce?-1:1))return true;
            try
            {
                var s=ReadRealSearch();
                return s.SourceId!=fit.Data.SeedSource||!SameBounds(s.Bounds,fit.Bounds)||
                    fit.Data.SearchSettings is { } old&&(!Near(s.FrequencyPercent,old.FrequencyPercent)||!Near(s.MinimumDampingRatio,old.MinimumDampingRatio)||!Near(s.MaximumDampingRatio,old.MaximumDampingRatio));
            }
            catch(ArgumentException){return true;}
        }
    }
    private static bool Near(double a,double b)=>ModalSearchComparison.Near(a,b);
    private static bool SameBounds(IReadOnlyList<RealModalBounds> a,IReadOnlyList<RealModalBounds> b)=>ModalSearchComparison.SameBounds(a,b);
    public void ApplyRealModalDefaults()
    {
        if(IsBusy||AdvancedModal is not {Selected.Count:>0} baseline)return;
        try
        {
            var percent=ModalSearchInput.Number(realFrequencyPercent,"默认频率偏移 (%)");var low=ModalSearchInput.Ratio(realMinimumDampingPercent,"默认阻尼下限 (%)");var high=ModalSearchInput.Ratio(realMaximumDampingPercent,"默认阻尼上限 (%)");
            var bounds=RealModalSearchSettings.Seeds(baseline,realSeedSource).Select(s=>RealModalSearchSettings.DefaultBounds(s,percent,low,high,baseline.Options.MinimumHz,baseline.Options.MaximumHz)).ToArray();
            new RealModalSearchSettings(realSeedSource,percent,low,high,bounds).Validate(baseline.Selected.Select(p=>p.PoleKey).ToArray());
            realDefaultsError="";SetRealBoundRows(bounds);
        }
        catch(ArgumentException e){realDefaultsError="无法应用默认范围："+e.Message;NotifyRealSearch();}
    }
    private void SetRealBoundRows(IReadOnlyList<RealModalBounds> bounds)
    {
        RealModalBoundRows=bounds.Select((b,i)=>new RealModalBoundRow(i+1,b,EditRealSearch)).ToArray();
        Changed(nameof(RealModalBoundRows));NotifyRealSearch();
    }
    private void RestoreRealSearch()
    {
        realDefaultsError="";
        var fit=AdvancedModal?.RealModal;var settings=fit?.Data.SearchSettings;
        realSeedSource=settings?.SeedSource??(fit?.Data.SeedSource=="refinement"&&HasSingleRefinement?RealModalSeedSource.ComplexRefinement:RealModalSeedSource.Original);
        if(!RealModalSeedSources.Any(o=>o.Kind==realSeedSource))realSeedSource=RealModalSeedSource.Original;
        var suggested = RealModalSearchSettings.SuggestedDampingRange(AdvancedModal is {Selected.Count:>0} source ? RealModalSearchSettings.Seeds(source,realSeedSource) : []);
        realFrequencyPercent=RealModalBoundRow.Text(settings?.FrequencyPercent??20);
        realMinimumDampingPercent=ModalSearchInput.PercentText(settings?.MinimumDampingRatio??suggested.Low);
        realMaximumDampingPercent=ModalSearchInput.PercentText(settings?.MaximumDampingRatio??suggested.High);
        var bounds=fit?.Bounds??(AdvancedModal is {Selected.Count:>0} b?RealModalSearchSettings.Seeds(b,realSeedSource).Select(s=>RealModalSearchSettings.DefaultBounds(s,20,suggested.Low,suggested.High,b.Options.MinimumHz,b.Options.MaximumHz)).ToArray():[]);
        SetRealBoundRows(bounds);
        foreach(var name in new[]{nameof(RealModalSeedSources),nameof(SelectedRealModalSeedSource),nameof(RealModalUseRefinementSeed),nameof(RealFrequencyPercent),nameof(RealMinimumDampingPercent),nameof(RealMaximumDampingPercent)})Changed(name);
    }
    private void EditRealSearch() { realDefaultsError="";NotifyRealSearch(); }
    private void NotifyRealSearch()
    {
        foreach(var name in new[]{nameof(RealModalSearchError),nameof(RealModalRunBlocker),nameof(RealModalSettingsPending),nameof(RealModalState),nameof(RealModalSeedSources)})Changed(name);
        FitRealModalCommand?.Refresh();ApplyRealModalDefaultsCommand?.Refresh();
        restoreRealSettingsCommand?.Refresh();Changed(nameof(RealSettingsRestoreUnavailable));
    }
    public IReadOnlyList<RealModalBoundary> RealModalAppliedBounds=>AdvancedModal?.RealModal?.Boundaries??[];
}
