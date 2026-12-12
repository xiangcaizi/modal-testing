using System.ComponentModel;
using ModalTesting.Core.Models;

namespace ModalTesting.Desktop.ViewModels;

public sealed class CommonSearchEditor(Action changed, Func<bool>? canEdit = null) : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    private string? identity;
    private string frequencyPercent="20", minimumDamping="0.01", maximumDamping="19.9";
    private bool continuePrevious;
    private Func<bool,IReadOnlyList<RealModalSeed>> seeds = _ => [];
    private double bandLow,bandHigh;
    private string[] displayKeys=[];
    private string applyError="";
    private ComplexModalSearchSettings? appliedSettings;
    public bool CanContinue { get; private set; }
    public bool ContinuePrevious { get=>continuePrevious; set { if(continuePrevious==value)return;continuePrevious=value;Edited(); } }
    public string FrequencyPercent {get=>frequencyPercent;set{if(frequencyPercent==value)return;frequencyPercent=value;Edited();}}
    public string MinimumDampingPercent {get=>minimumDamping;set{if(minimumDamping==value)return;minimumDamping=value;Edited();}}
    public string MaximumDampingPercent {get=>maximumDamping;set{if(maximumDamping==value)return;maximumDamping=value;Edited();}}
    public IReadOnlyList<RealModalBoundRow> Rows {get;private set;}=[];
    public RelayCommand ApplyDefaultsCommand => apply ??= new(ApplyDefaults,()=>CanEdit && Rows.Count>0);
    public RelayCommand RestoreAppliedCommand => restore ??= new(()=>RestoreApplied(),()=>CanEdit && SettingsPending);
    private RelayCommand? apply, restore;
    private bool CanEdit => canEdit?.Invoke() ?? true;
    public bool SettingsPending
    {
        get
        {
            if (appliedSettings is null) return false;
            try { return applyError.Length > 0 || !ModalSearchComparison.Same(Read(), appliedSettings); }
            catch (ArgumentException) { return true; }
        }
    }
    public string PendingNotice => SettingsPending ? "精修设置待计算；参数、曲线、保存与导出仍使用已计算结果。" : "";
    public void Bind(string? key, double low, double high, Func<bool,IReadOnlyList<RealModalSeed>> source, bool available,
        ComplexModalSearchSettings? settings, IReadOnlyList<RealModalBounds>? applied, bool force=false)
    {
        seeds=source;bandLow=low;bandHigh=high;CanContinue=available;
        appliedSettings=available && applied is not null ? new(settings?.SeedSource??ComplexModalSeedSource.Original,
            settings?.FrequencyPercent??20,settings?.MinimumDampingRatio??.0001,settings?.MaximumDampingRatio??.199,applied.ToArray()) : null;
        if(force||identity!=key)
        {
            var suggested = RealModalSearchSettings.SuggestedDampingRange(seeds(false));
            identity=key;continuePrevious=settings?.SeedSource==ComplexModalSeedSource.PreviousComplex&&available;
            frequencyPercent=RealModalBoundRow.Text(settings?.FrequencyPercent??20);minimumDamping=ModalSearchInput.PercentText(settings?.MinimumDampingRatio??suggested.Low);maximumDamping=ModalSearchInput.PercentText(settings?.MaximumDampingRatio??suggested.High);
            var bounds=applied??seeds(false).Select(s=>RealModalSearchSettings.DefaultBounds(s,20,suggested.Low,suggested.High,low,high)).ToArray();
            Rows=bounds.Select((b,i)=>new RealModalBoundRow(i+1,b,Edited)).ToArray();applyError="";
        }
        if(!available && continuePrevious) { continuePrevious=false;applyError=""; }
        Notify();
    }
    public ComplexModalSearchSettings Read()
    {
        if(applyError.Length>0)throw new ArgumentException(applyError);
        if(continuePrevious&&!CanContinue)throw new ArgumentException("尚无可继续的精修结果。");
        var s=new ComplexModalSearchSettings(continuePrevious?ComplexModalSeedSource.PreviousComplex:ComplexModalSeedSource.Original,
            ModalSearchInput.Number(FrequencyPercent,"默认频率偏移 (%)"),ModalSearchInput.Ratio(MinimumDampingPercent,"默认阻尼下限 (%)"),ModalSearchInput.Ratio(MaximumDampingPercent,"默认阻尼上限 (%)"),seeds(false).Select(s=>Rows.Single(r=>r.PoleKey==s.PoleKey).Read()).ToArray());
        s.Validate(seeds(false).Select(s=>s.PoleKey).ToArray());return s;
    }
    public RealModalSearchSettings ReadMatrix()
    {
        var s=Read();return new(continuePrevious?RealModalSeedSource.PreviousRealModal:RealModalSeedSource.Original,s.FrequencyPercent,s.MinimumDampingRatio,s.MaximumDampingRatio,s.Bounds);
    }
    public string Error { get {if(Rows.Count==0)return "";try{Read();return applyError;}catch(ArgumentException e){return e.Message;}} }
    public void SetDisplayOrder(IEnumerable<string> keys)
    {
        displayKeys=keys.ToArray();
        if(!displayKeys.ToHashSet().SetEquals(Rows.Select(r=>r.PoleKey)))return;
        Rows=displayKeys.Select((key,i)=>{var row=Rows.Single(r=>r.PoleKey==key);row.SetNumber(i+1);return row;}).ToArray();Notify();
    }
    public void ApplyDefaults()
    {
        if (!CanEdit || Rows.Count == 0) return;
        try
        {
            var percent=ModalSearchInput.Number(FrequencyPercent,"默认频率偏移 (%)");var low=ModalSearchInput.Ratio(MinimumDampingPercent,"默认阻尼下限 (%)");var high=ModalSearchInput.Ratio(MaximumDampingPercent,"默认阻尼上限 (%)");
            var bounds=seeds(continuePrevious).Select(s=>RealModalSearchSettings.DefaultBounds(s,percent,low,high,bandLow,bandHigh)).ToArray();
            new ComplexModalSearchSettings(continuePrevious?ComplexModalSeedSource.PreviousComplex:ComplexModalSeedSource.Original,percent,low,high,bounds).Validate(seeds(false).Select(s=>s.PoleKey).ToArray());
            Rows=bounds.Select((b,i)=>new RealModalBoundRow(i+1,b,Edited)).ToArray();applyError="";SetDisplayOrder(displayKeys);
        }
        catch(ArgumentException e) { applyError=e.Message; }
        Notify();
    }
    public bool RestoreApplied()
    {
        if (!CanEdit || !SettingsPending || appliedSettings is not { } settings) return false;
        continuePrevious=settings.SeedSource==ComplexModalSeedSource.PreviousComplex;
        frequencyPercent=RealModalBoundRow.Text(settings.FrequencyPercent);
        minimumDamping=ModalSearchInput.PercentText(settings.MinimumDampingRatio);maximumDamping=ModalSearchInput.PercentText(settings.MaximumDampingRatio);
        Rows=settings.Bounds.Select((b,i)=>new RealModalBoundRow(i+1,b,Edited)).ToArray();applyError="";
        SetDisplayOrder(displayKeys);Notify();return true;
    }
    public void RefreshCommands() { apply?.Refresh();restore?.Refresh(); }
    private void Notify() {PropertyChanged?.Invoke(this,new(null));RefreshCommands();changed();}
    private void Edited() {applyError="";Notify();}
}
