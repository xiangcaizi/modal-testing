using System.ComponentModel;
using System.Globalization;
using ModalTesting.Core.Models;

namespace ModalTesting.Desktop.ViewModels;

public sealed record RealModalSeedOption(RealModalSeedSource Kind,string Label);
public sealed class RealModalBoundRow : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    private readonly Action changed;
    public int Number { get; private set; }
    internal void SetNumber(int value) { Number=value;PropertyChanged?.Invoke(this,new(nameof(Number))); }
    public string PoleKey { get; }
    private string minimumHz,maximumHz,minimumDamping,maximumDamping;
    public RealModalBoundRow(int number,RealModalBounds bounds,Action changed)
    {
        Number=number;PoleKey=bounds.PoleKey;this.changed=changed;
        minimumHz=Text(bounds.MinimumFrequencyHz);maximumHz=Text(bounds.MaximumFrequencyHz);
        minimumDamping=Text(100*bounds.MinimumDampingRatio);maximumDamping=Text(100*bounds.MaximumDampingRatio);
    }
    public string MinimumHz {get=>minimumHz;set=>Edit(ref minimumHz,value,nameof(MinimumHz));}
    public string MaximumHz {get=>maximumHz;set=>Edit(ref maximumHz,value,nameof(MaximumHz));}
    public string MinimumDampingPercent {get=>minimumDamping;set=>Edit(ref minimumDamping,value,nameof(MinimumDampingPercent));}
    public string MaximumDampingPercent {get=>maximumDamping;set=>Edit(ref maximumDamping,value,nameof(MaximumDampingPercent));}
    private void Edit(ref string field,string value,string name) {if(field==value)return;field=value;PropertyChanged?.Invoke(this,new(name));changed();}
    public RealModalBounds Read()
    {
        try
        {
            var b=new RealModalBounds(PoleKey,NumberValue(MinimumHz),NumberValue(MaximumHz),NumberValue(MinimumDampingPercent)/100,NumberValue(MaximumDampingPercent)/100);
            b.Validate();return b;
        }
        catch(ArgumentException e) {throw new ArgumentException($"第 {Number} 阶：{e.Message}");}
    }
    internal static string Text(double n)=>n.ToString("G12",CultureInfo.InvariantCulture);
    internal static double NumberValue(string text)=>double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out var n)&&double.IsFinite(n)?n:throw new ArgumentException("请输入有限数值，使用小数点。");
}

public sealed partial class MainWindowViewModel
{
    private static readonly RealModalSeedOption[] RealSeedOptions=[new(RealModalSeedSource.Original,"原重构"),new(RealModalSeedSource.ComplexRefinement,"复数精修"),new(RealModalSeedSource.PreviousRealModal,"继续上次实模态精修")];
    private RealModalSeedSource realSeedSource;
    private string realFrequencyPercent="20",realMinimumDampingPercent="0.01",realMaximumDampingPercent="19.9";
    public IReadOnlyList<RealModalSeedOption> RealModalSeedSources=>RealSeedOptions.Where(o=>o.Kind==RealModalSeedSource.Original||o.Kind==RealModalSeedSource.ComplexRefinement&&HasSingleRefinement||o.Kind==RealModalSeedSource.PreviousRealModal&&HasRealModal).ToArray();
    public RealModalSeedOption SelectedRealModalSeedSource
    {
        get=>RealSeedOptions.Single(o=>o.Kind==realSeedSource);
        set {if(!IsBusy&&value is not null&&RealModalSeedSources.Contains(value)){realSeedSource=value.Kind;Changed(nameof(SelectedRealModalSeedSource));Changed(nameof(RealModalUseRefinementSeed));NotifyRealSearch();}}
    }
    public string RealFrequencyPercent {get=>realFrequencyPercent;set {if(!IsBusy&&Set(ref realFrequencyPercent,value))NotifyRealSearch();}}
    public string RealMinimumDampingPercent {get=>realMinimumDampingPercent;set {if(!IsBusy&&Set(ref realMinimumDampingPercent,value))NotifyRealSearch();}}
    public string RealMaximumDampingPercent {get=>realMaximumDampingPercent;set {if(!IsBusy&&Set(ref realMaximumDampingPercent,value))NotifyRealSearch();}}
    public IReadOnlyList<RealModalBoundRow> RealModalBoundRows {get;private set;}=[];
    public RelayCommand ApplyRealModalDefaultsCommand {get;private set;}=null!;
    private RealModalSearchSettings ReadRealSearch()
    {
        var settings=new RealModalSearchSettings(realSeedSource,RealModalBoundRow.NumberValue(realFrequencyPercent),RealModalBoundRow.NumberValue(realMinimumDampingPercent)/100,RealModalBoundRow.NumberValue(realMaximumDampingPercent)/100,RealModalBoundRows.Select(r=>r.Read()).ToArray());
        settings.Validate(AdvancedModal?.Selected.Select(p=>p.PoleKey).ToArray()??[]);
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
    private static bool Near(double a,double b)=>Math.Abs(a-b)<=1e-11*Math.Max(1,Math.Max(Math.Abs(a),Math.Abs(b)));
    private static bool SameBounds(IReadOnlyList<RealModalBounds> a,IReadOnlyList<RealModalBounds> b)=>a.Count==b.Count&&a.Zip(b).All(p=>p.First.PoleKey==p.Second.PoleKey&&
        Near(p.First.MinimumFrequencyHz,p.Second.MinimumFrequencyHz)&&Near(p.First.MaximumFrequencyHz,p.Second.MaximumFrequencyHz)&&Near(p.First.MinimumDampingRatio,p.Second.MinimumDampingRatio)&&Near(p.First.MaximumDampingRatio,p.Second.MaximumDampingRatio));
    public void ApplyRealModalDefaults()
    {
        if(IsBusy||AdvancedModal is not {Selected.Count:>0} baseline)return;
        try
        {
            var percent=RealModalBoundRow.NumberValue(realFrequencyPercent);var low=RealModalBoundRow.NumberValue(realMinimumDampingPercent)/100;var high=RealModalBoundRow.NumberValue(realMaximumDampingPercent)/100;
            var bounds=RealModalSearchSettings.Seeds(baseline,realSeedSource).Select(s=>RealModalSearchSettings.DefaultBounds(s,percent,low,high,baseline.Options.MinimumHz,baseline.Options.MaximumHz)).ToArray();
            new RealModalSearchSettings(realSeedSource,percent,low,high,bounds).Validate(baseline.Selected.Select(p=>p.PoleKey).ToArray());
            SetRealBoundRows(bounds);ErrorMessage="";
        }
        catch(ArgumentException e){ErrorMessage="无法应用默认范围："+e.Message;}
    }
    private void SetRealBoundRows(IReadOnlyList<RealModalBounds> bounds)
    {
        RealModalBoundRows=bounds.Select((b,i)=>new RealModalBoundRow(i+1,b,NotifyRealSearch)).ToArray();
        Changed(nameof(RealModalBoundRows));NotifyRealSearch();
    }
    private void RestoreRealSearch()
    {
        var fit=AdvancedModal?.RealModal;var settings=fit?.Data.SearchSettings;
        realSeedSource=settings?.SeedSource??(fit?.Data.SeedSource=="refinement"&&HasSingleRefinement?RealModalSeedSource.ComplexRefinement:RealModalSeedSource.Original);
        if(!RealModalSeedSources.Any(o=>o.Kind==realSeedSource))realSeedSource=RealModalSeedSource.Original;
        realFrequencyPercent=RealModalBoundRow.Text(settings?.FrequencyPercent??20);
        realMinimumDampingPercent=RealModalBoundRow.Text(100*(settings?.MinimumDampingRatio??.0001));
        realMaximumDampingPercent=RealModalBoundRow.Text(100*(settings?.MaximumDampingRatio??.199));
        var bounds=fit?.Bounds??(AdvancedModal is {Selected.Count:>0} b?RealModalSearchSettings.Seeds(b,realSeedSource).Select(s=>RealModalSearchSettings.DefaultBounds(s,20,.0001,.199,b.Options.MinimumHz,b.Options.MaximumHz)).ToArray():[]);
        SetRealBoundRows(bounds);
        foreach(var name in new[]{nameof(RealModalSeedSources),nameof(SelectedRealModalSeedSource),nameof(RealModalUseRefinementSeed),nameof(RealFrequencyPercent),nameof(RealMinimumDampingPercent),nameof(RealMaximumDampingPercent)})Changed(name);
    }
    private void NotifyRealSearch()
    {
        foreach(var name in new[]{nameof(RealModalSearchError),nameof(RealModalRunBlocker),nameof(RealModalSettingsPending),nameof(RealModalState),nameof(RealModalSeedSources)})Changed(name);
        FitRealModalCommand?.Refresh();ApplyRealModalDefaultsCommand?.Refresh();
    }
    public IReadOnlyList<RealModalBoundary> RealModalAppliedBounds=>AdvancedModal?.RealModal?.Boundaries??[];
}
