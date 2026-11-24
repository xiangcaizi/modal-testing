using System.ComponentModel;
using ModalTesting.Core.Models;
using ModalTesting.Numerics.ModalFitting;
using OxyPlot;
using OxyPlot.Axes;
using OxyPlot.Legends;
using OxyPlot.Series;

namespace ModalTesting.Desktop.ViewModels;

public sealed record DuplicateChoiceOption(DuplicateChoice Choice,string Label);
public sealed record DuplicateComparisonRow(string Label,string Global,string Local,string LocalChange,string State);

public sealed class SingleDuplicateReviewModel : INotifyPropertyChanged, IDisposable
{
    private readonly MainWindowViewModel owner;
    private readonly AdvancedModalResult scan;
    private readonly Guid measurementId;
    private readonly bool noiseConfirmed;
    private readonly string[] originalKeys;
    private string[] activeKeys;
    private CancellationTokenSource? cancellation;
    private bool disposed, applying, invalidated;
    private SingleDuplicatePair? pair;
    private DuplicateChoiceOption choice;
    public SingleDuplicateReviewModel(MainWindowViewModel owner)
    {
        if(!owner.CanReviewSingleDuplicates || owner.AdvancedModal is null) throw new ArgumentException("先勾选 2—16 个候选并完成待应用的扫描或判据。");
        this.owner=owner;scan=owner.AdvancedModal;measurementId=owner.CurrentMeasurement!.Id;
        noiseConfirmed=owner.SingleCandidateNoiseConfirmed;
        originalKeys=owner.AdvancedRows.Where(r=>r.Included).Select(r=>r.Pole.Key).ToArray();activeKeys=originalKeys.ToArray();
        Pairs=SingleDuplicateCandidates.Find(scan,originalKeys);pair=Pairs.FirstOrDefault();choice=Choices[0];
        Context=$"{owner.CurrentMeasurement.Name} · 当前勾选 {originalKeys.Length} 个 · 已计算 {scan.Options.MinimumHz:G6}—{scan.Options.MaximumHz:G6} Hz";
        Status=pair is null ? "当前勾选没有符合本次检查范围的断链组合。仍可关闭后人工复核其他候选。" : "先计算三种保留方案，再选择是否应用。关闭窗口不会自动应用。";
        ComputeCommand=new(()=>_=ComputeAsync(),()=>IsCurrent&&!IsComputing&&!HasApplied&&pair is not null);
        CancelCommand=new(()=>cancellation?.Cancel(),()=>IsComputing);
        ApplyCommand=new(Apply,()=>CanApply);
        RestoreCommand=new(Restore,()=>IsCurrent&&!IsComputing&&HasApplied);
        SaveVersionCommand=new(SaveVersion,()=>IsCurrent&&!IsComputing&&scan.Selected.Count>0);
        owner.PropertyChanged+=OwnerChanged;
    }
    public IReadOnlyList<DuplicateChoiceOption> Choices { get; } = [new(DuplicateChoice.Both,"保留两者"),new(DuplicateChoice.OnlyA,"仅保留 A"),new(DuplicateChoice.OnlyB,"仅保留 B")];
    public IReadOnlyList<SingleDuplicatePair> Pairs { get; }
    public string Context { get; }
    public string ComparisonScope => "对照当前勾选重新计算的原重构，其他候选保持。" + (scan.Refinement is not null ? "已有精修与采用状态仍保留；这里不比较精修结果。" : "");
    public string Evidence => pair?.Evidence ?? "只检查已勾选、频率和阻尼相近且隔一个阶次的两条不同链；未发现不表示已排除所有重复。";
    public string PairParameters => pair is null ? "" : $"A：{pair.A.FrequencyHz:G7} Hz / 阻尼 {pair.A.DampingPercent:G5}% / {pair.A.Order} 阶；B：{pair.B.FrequencyHz:G7} Hz / 阻尼 {pair.B.DampingPercent:G5}% / {pair.B.Order} 阶。";
    public string Range => Preview is null ? "尚未计算局部曲线。" : $"局部对照 {Preview.MinimumHz:G6}—{Preview.MaximumHz:G6} Hz；表格同时列出整段误差。误差为复数残差范数比。";
    public string Failures => Preview is null ? "" : string.Join("\n",Preview.Variants.Where(v=>v.Failure is not null).Select(v=>v.Label+"："+v.Failure));
    public string ChoiceSummary => Chosen is not {} v ? "" : v.Model is null ? v.Label+"：无法计算，不能应用。" :
        $"{v.Label}：整段误差 {Number(v.Model.RelativeError)}；局部误差 {Number(v.LocalError)}。三种方案的数值对照见“误差与依据”。";
    public string Status { get; private set; }
    public bool IsComputing { get; private set; }
    public bool HasApplied => !activeKeys.ToHashSet().SetEquals(originalKeys);
    private bool SnapshotMatches => ReferenceEquals(owner.AdvancedModal,scan)&&owner.CurrentMeasurement?.Id==measurementId&&owner.HasAdvancedScan&&!owner.SingleScanPending&&!owner.SingleCandidatePolicyPending&&owner.SingleCandidateNoiseConfirmed==noiseConfirmed&&
        owner.AdvancedRows.Where(r=>r.Included).Select(r=>r.Pole.Key).ToHashSet().SetEquals(activeKeys);
    public bool IsCurrent => !disposed&&!invalidated&&!owner.IsBusy&&SnapshotMatches;
    public bool CanChoosePair => IsCurrent&&!IsComputing&&!HasApplied;
    public bool CanChoosePlan => IsCurrent&&!IsComputing&&Preview is not null;
    public SingleDuplicatePair? SelectedPair
    {
        get=>pair;
        set { if(!CanChoosePair || value is null || !Pairs.Contains(value)||ReferenceEquals(value,pair))return;
            pair=value;Preview=null;AmplitudePlot=null;ResidualPlot=null;Rows=[];choice=Choices[0];Status="候选组已变化，请重新计算对照。";Refresh(); }
    }
    public DuplicateChoiceOption SelectedChoice
    { get=>choice; set { if(!CanChoosePlan||!Choices.Contains(value)||ReferenceEquals(choice,value))return;choice=value;Refresh(); } }
    public SingleDuplicatePreview? Preview { get; private set; }
    public IReadOnlyList<DuplicateComparisonRow> Rows { get; private set; }=[];
    public PlotModel? AmplitudePlot { get; private set; }
    public PlotModel? ResidualPlot { get; private set; }
    public RelayCommand ComputeCommand { get; }
    public RelayCommand CancelCommand { get; }
    public RelayCommand ApplyCommand { get; }
    public RelayCommand RestoreCommand { get; }
    public RelayCommand SaveVersionCommand { get; }
    private DuplicateVariant? Chosen => Preview?.Variants.Single(v=>v.Choice==choice.Choice);
    private bool CanApply => IsCurrent&&!IsComputing&&Preview?.Variants[0].Model is not null&&Chosen is {Model:not null} v&&!activeKeys.ToHashSet().SetEquals(v.Keys);

    public async Task ComputeAsync(CancellationToken token=default)
    {
        if(!ComputeCommand.CanExecute(null)||pair is null)return;
        using var cts=CancellationTokenSource.CreateLinkedTokenSource(token);cancellation=cts;
        var requested=pair;IsComputing=true;Preview=null;Rows=[];AmplitudePlot=null;ResidualPlot=null;Status="正在计算三种保留方案…";Refresh();
        try
        {
            var result=await Task.Run(()=>SingleDuplicatePreview.Calculate(scan,originalKeys,requested.Key,cts.Token),cts.Token);
            cts.Token.ThrowIfCancellationRequested();
            if(!IsCurrent||!ReferenceEquals(pair,requested))return;
            Preview=result;choice=Choices[0];
            Rows=result.Variants.Select(v=>new DuplicateComparisonRow(v.Label,Number(v.Model?.RelativeError),Number(v.LocalError),
                v.LocalError is {} a&&result.Variants[0].LocalError is {} b?$"{100*(a-b):+0.000000;-0.000000;0} 个百分点":"—",v.Failure is null?"已计算":"不可用")).ToArray();
            AmplitudePlot=Plot(false);ResidualPlot=Plot(true);
            Status=result.Variants.All(v=>v.Model is not null)?"三种方案已计算。默认保留两者；选择其他方案后，点击“应用到勾选”。":"有方案无法重构，请在“误差与依据”查看原因。原勾选保持。";
        }
        catch(OperationCanceledException){if(IsCurrent)Status="已取消计算；原勾选与结果保持。";}
        catch(Exception e)when(e is ArgumentException or InvalidOperationException or ArithmeticException){Status="无法计算对照："+e.Message;}
        finally{cancellation=null;IsComputing=false;Refresh();}
    }
    private static string Number(double? x)=>x is {} v ? v>0&&v*100<1e-6?"＜0.000001%":$"{v*100:G7}%" : "—";
    private void Apply()
    {
        if(!CanApply||Chosen is not {} v)return;
        SetDraft(v.Keys.ToArray(),"已应用到待重构勾选。原结果保持；可恢复本次勾选，或关闭后“计算所选模态”。");
    }
    private void Restore()
    { if(RestoreCommand.CanExecute(null))SetDraft(originalKeys,"已恢复打开本窗口时的勾选；已提交结果保持。"); }
    private void SetDraft(string[] keys,string message)
    {
        applying=true;
        try
        {
            if(owner.TryApplyDuplicateDraft(scan,measurementId,activeKeys,keys)){activeKeys=keys.ToArray();Status=message;}
            else{invalidated=true;Status="上下文已变化，请关闭后重新打开复核。";}
        }
        finally{applying=false;Refresh();}
    }
    private void SaveVersion()
    {
        if(!SaveVersionCommand.CanExecute(null))return;
        var oldName=owner.AnalysisVersionName;
        try { owner.AnalysisVersionName="重复复核前 "+DateTime.Now.ToString("HH:mm:ss");
            Status=owner.SaveSingleAnalysisVersion()?"已保留已提交结果的分析版本（包含精修采用状态）；Ctrl+S 写入工程。未提交勾选不作为结果保存。":owner.ErrorMessage; }
        finally{owner.AnalysisVersionName=oldName;Refresh();}
    }
    private void OwnerChanged(object? sender,PropertyChangedEventArgs e)
    {
        if(disposed||applying)return;
        if(!SnapshotMatches){invalidated=true;cancellation?.Cancel();Status="测量、扫描、判据或勾选已变化。当前对照已失效，请关闭后重新打开。";}
        else if(owner.IsBusy)cancellation?.Cancel();
        Refresh();
    }
    private PlotModel Plot(bool residual)
    {
        var plot=new PlotModel{DefaultFont="Microsoft YaHei UI",DefaultFontSize=12,Background=OxyColors.White};
        plot.Axes.Add(new LinearAxis{Position=AxisPosition.Bottom,Title="频率 (Hz)",Minimum=Preview!.MinimumHz,Maximum=Preview.MaximumHz});
        plot.Axes.Add(new LinearAxis{Position=AxisPosition.Left,Title=residual?"|原始频响 − 重构| (m/N)":"|频响| (m/N)",StringFormat="G3"});
        plot.Legends.Add(new Legend{LegendPlacement=LegendPlacement.Outside,LegendPosition=LegendPosition.TopCenter,LegendOrientation=LegendOrientation.Horizontal,LegendFontSize=11});
        var samples=scan.Band.Where(s=>s.FrequencyHz>=Preview.MinimumHz&&s.FrequencyHz<=Preview.MaximumHz).ToArray();
        if(!residual){var observed=new LineSeries{Title="原始频响",Color=OxyColors.Black,StrokeThickness=1.4};observed.Points.AddRange(samples.Select(s=>new DataPoint(s.FrequencyHz,s.Magnitude)));plot.Series.Add(observed);}
        foreach(var v in Preview.Variants.Where(v=>v.Model is not null))
        {
            var line=new LineSeries{Title=v.Choice switch{DuplicateChoice.Both=>"保留两者",DuplicateChoice.OnlyA=>"仅 A",_=>"仅 B"},Color=OxyColor.Parse(v.Choice switch{DuplicateChoice.Both=>"#2458A6",DuplicateChoice.OnlyA=>"#A45B12",_=>"#28755B"}),
                LineStyle=v.Choice switch{DuplicateChoice.Both=>LineStyle.Solid,DuplicateChoice.OnlyA=>LineStyle.Dash,_=>LineStyle.Dot},StrokeThickness=2};
            line.Points.AddRange(samples.Select(s=>new DataPoint(s.FrequencyHz,residual?(s.Value-v.Model!.ResponseAt(s.FrequencyHz)).Magnitude:v.Model!.ResponseAt(s.FrequencyHz).Magnitude)));plot.Series.Add(line);
        }
        return plot;
    }
    private void Refresh()
    {
        if(disposed)return;
        foreach(var name in new[]{nameof(SelectedPair),nameof(SelectedChoice),nameof(Status),nameof(IsComputing),nameof(HasApplied),nameof(IsCurrent),nameof(CanChoosePair),nameof(CanChoosePlan),nameof(Evidence),nameof(PairParameters),nameof(Range),nameof(Failures),nameof(ChoiceSummary),nameof(Rows),nameof(AmplitudePlot),nameof(ResidualPlot)})
            PropertyChanged?.Invoke(this,new(name));
        ComputeCommand.Refresh();CancelCommand.Refresh();ApplyCommand.Refresh();RestoreCommand.Refresh();SaveVersionCommand.Refresh();
    }
    public event PropertyChangedEventHandler? PropertyChanged;
    public void Dispose(){if(disposed)return;disposed=true;cancellation?.Cancel();owner.PropertyChanged-=OwnerChanged;}
}
