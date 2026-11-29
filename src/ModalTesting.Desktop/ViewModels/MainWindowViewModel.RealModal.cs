using ModalTesting.Core.Models;
using ModalTesting.Numerics.ModalFitting;
using ModalTesting.Storage.Exports;
using OxyPlot;
using OxyPlot.Axes;
using OxyPlot.Legends;
using OxyPlot.Series;

namespace ModalTesting.Desktop.ViewModels;

public sealed record RealModalBasisOption(RealModalBasis Kind, string Label);
public sealed partial class MainWindowViewModel
{
    public IReadOnlyList<RealModalBasisOption> RealModalBases { get; } = [new(RealModalBasis.TransferUnitMass,"传递频响 · 单位质量归一化"),new(RealModalBasis.DrivingPoint,"同点同向 · 测点等效参数")];
    private RealModalBasisOption realModalBasis = new(RealModalBasis.TransferUnitMass,"传递频响 · 单位质量归一化");
    private bool realModalReverseForce;
    public bool RealModalUseRefinementSeed { get => realSeedSource==RealModalSeedSource.ComplexRefinement; set => SelectedRealModalSeedSource=RealSeedOptions.Single(o=>o.Kind==(value?RealModalSeedSource.ComplexRefinement:RealModalSeedSource.Original)); }
    public bool RealModalNonnegative { get => realModalBasis.Kind == RealModalBasis.DrivingPoint; set => SelectedRealModalBasisKind = value ? RealModalBasis.DrivingPoint : RealModalBasis.TransferUnitMass; }
    public RealModalBasisOption SelectedRealModalBasis { get => realModalBasis; set { if(!IsBusy && value is not null && RealModalBases.Contains(value) && Set(ref realModalBasis,value)) NotifyRealModal(); } }
    public RealModalBasis SelectedRealModalBasisKind { get=>realModalBasis.Kind; set { if(RealModalBases.FirstOrDefault(b=>b.Kind==value) is { } option) SelectedRealModalBasis=option; } }
    public bool RealModalReverseForce { get => realModalReverseForce; set { if(!IsBusy && Set(ref realModalReverseForce,value)) NotifyRealModal(); } }
    public bool HasRealModal => AdvancedModal?.RealModal is not null;
    public IReadOnlyList<RealModalParameter> RealModalParameters => AdvancedModal?.RealModal?.Parameters ?? [];
    public IReadOnlyList<SingleFrfParameter> RealEquivalentParameters => HasRealModal && CurrentMeasurement is { } d ? SingleFrfParameters.Calculate(AdvancedModal!, d, SingleModalResultKind.RealModal) : [];
    public string RealModalConvention => realModalBasis.Kind==RealModalBasis.TransferUnitMass
        ? "拟合带符号实数贡献；等效参数按已有贡献系数换算。"
        : "拟合时限制方向修正后的贡献非负；零贡献不能换算有限质量。";
    public string RealModalState => AdvancedModal?.RealModal is not { } fit ? "使用已选模态作为初值，拟合频响实部与虚部。" :
        $"实模态已计算 · 复数误差 {100*fit.RelativeError:G4}%"+(fit.NeedsReview?" · 需复核，可导出":" · 当前拟合条件满足")+
        (RealModalSettingsPending?" · 设置待计算，保存/导出沿用上次结果":"");
    public string RealModalInterpretation => CurrentMeasurement is { } d ? SingleFrfParameters.Relationship(d) : "测量关系未确认";
    public string RealModalVisibleConvention => RealModalConvention;
    public string RealModalMassHeader => "等效质量\nkg";
    public string RealModalDetails => AdvancedModal?.RealModal is not { } fit ? "" :
        $"{fit.StopDescription} · {fit.Data.Iterations} 次迭代\n"+
        (fit.Data.InitialRelativeError is { } before?$"本次初值误差 {100*before:G5}% → {100*fit.RelativeError:G5}%\n":"")+
        string.Join("；",fit.InitializationNotes.Concat(fit.ReviewReasons))+"\n未加权复数最小二乘；U/L 为整条模型残余项。";
    public PlotModel? RealModalPlot { get; private set; }
    public RelayCommand ClearRealModalCommand {get;private set;}=null!;
    public RelayCommand FitRealModalCommand { get; private set; } = null!;
    public RelayCommand ExportRealModalCommand { get; private set; } = null!;
    public RelayCommand OpenRealModalFromExportCommand { get; private set; } = null!;
    public bool RealModalNavigationRequested { get; private set; }
    public bool ConsumeRealModalNavigationRequest()
    {
        var requested = RealModalNavigationRequested;
        RealModalNavigationRequested = false;
        return requested;
    }
    private void InitializeRealModal()
    {
        ClearRealModalCommand=new(ClearRealRefinement,()=>!IsBusy&&HasRealModal);
        FitRealModalCommand=new(()=>_ = FitRealModalAsync(),()=>CanRefineSingle && RealModalSearchError.Length==0);
        ApplyRealModalDefaultsCommand=new(ApplyRealModalDefaults,()=>!IsBusy && HasAdvancedReconstruction);
        OpenRealModalFromExportCommand = new(() =>
        {
            RealModalNavigationRequested = true;
            ShowAnalysisResult(MultiModeSource.ImportedFrf, AnalysisFitKind.Advanced, updateDraft: false);
            Changed(nameof(RealModalNavigationRequested));
        }, () => !IsBusy && HasAdvancedReconstruction);
        ExportRealModalCommand=new(()=>
        {
            SelectSingleModalResult(SingleModalResultKind.RealModal);
            if(!PrepareCurrentDynamicsExport()) return;
            SelectedDynamicsResult=DynamicsResults.Single(r=>r.Kind==DynamicsResultSelection.RealModal);
        },()=>!IsBusy && HasRealModal);
    }
    public async Task FitRealModalAsync(CancellationToken token=default)
    {
        if(!CanRefineSingle || AdvancedModal is not { } baseline) return;
        using var cancel=CancellationTokenSource.CreateLinkedTokenSource(token);advancedCancellation=cancel;
        var basis=realModalBasis.Kind;var polarity=realModalReverseForce?-1:1;
        var drafts=CaptureRefinementDrafts();
        try
        {
            var settings=ReadRealSearch();
            IsBusy=true;ErrorMessage="";NotifyRealModal();
            var progress=new Progress<int>(i=>{if(ReferenceEquals(advancedCancellation,cancel)) StatusText=$"实模态动力学拟合：第 {i} 次迭代…";});
            var fit=await Task.Run(()=>RealModalFitter.Fit(baseline,basis,polarity,cancel.Token,progress,searchSettings:settings),cancel.Token);
            cancel.Token.ThrowIfCancellationRequested();
            RestoreAdvanced(new(baseline.Input,baseline.Options,baseline.Orders,baseline.Selected,baseline.UpperResidual,baseline.LowerResidual,
                baseline.Refinement?.Data,CurrentSignalTransfer,baseline.CandidateReview?.Data,baseline.RefinementAdopted,fit.Data,SingleModalResultKind.RealModal));
            RestoreRefinementDrafts(drafts,restoreReal:false);
            RefreshAnalysisState();MarkProjectChanged();StatusText=RealModalState;RequestSingleModalResults();
        }
        catch(OperationCanceledException) { StatusText="已取消，已有结果保留。"; }
        catch(Exception e) when(e is ArgumentException or InvalidOperationException or ArithmeticException) { ErrorMessage="无法计算实模态："+e.Message; }
        finally { advancedCancellation=null;IsBusy=false;RefreshAdvancedCommands(); }
    }
    private void RestoreRealModal()
    {
        var data=AdvancedModal?.RealModal?.Data;
        realModalBasis=RealModalBases.Single(o=>o.Kind==(data?.Basis??RealModalBasis.TransferUnitMass));realModalReverseForce=data?.ForcePolarity==-1;
        RestoreRealSearch();
        Changed(nameof(RealModalUseRefinementSeed));
        Changed(nameof(SelectedRealModalBasis));Changed(nameof(RealModalReverseForce));NotifyRealModal();
    }
    private void NotifyRealModal()
    {
        foreach(var name in new[]{nameof(HasRealModal),nameof(RealModalParameters),nameof(RealModalState),nameof(RealModalConvention),nameof(RealModalInterpretation),nameof(RealModalVisibleConvention),nameof(RealModalMassHeader),nameof(RealModalDetails)}) Changed(name);
        Changed(nameof(SelectedRealModalBasisKind));
        NotifyRealSearch();Changed(nameof(RealModalAppliedBounds));
        Changed(nameof(RealModalNonnegative));Changed(nameof(RealEquivalentParameters));
        ClearRealModalCommand?.Refresh();FitRealModalCommand?.Refresh();ExportRealModalCommand?.Refresh();OpenRealModalFromExportCommand?.Refresh();RebuildRealModalPlot();
    }
    private void RebuildRealModalPlot()
    {
        RealModalPlot=null;
        if(AdvancedModal is { RealModal: { } fit } baseline)
        {
            var kind=AnalysisCurve.Kind;
            var plot=new PlotModel{Title="实测与实模态",TitleFontSize=13,DefaultFont="Microsoft YaHei UI",Background=OxyColors.White};
            plot.Legends.Add(new Legend{LegendPosition=LegendPosition.TopRight});
            plot.Axes.Add(new ModalPlotAxis{Position=AxisPosition.Bottom,Title="频率 (Hz)"});
            plot.Axes.Add(new ModalPlotAxis{Position=AxisPosition.Left,Title=kind==CurveKind.Phase?"相位 (°)":"位移/力 (m/N)"});
            foreach(var (name,points,color) in new[]{("实测",baseline.Band,OxyColor.Parse("#64748B")),("实模态",fit.Samples,OxyColor.Parse("#147D64"))})
            {
                var series=new LineSeries{Title=name,Color=color,StrokeThickness=1.5};
                ModalResultPlots.ConfigureTracker(series, AnalysisCurve.Label);
                foreach(var s in points) series.Points.Add(new(s.FrequencyHz,kind switch {CurveKind.Phase=>s.Magnitude==0?double.NaN:s.Value.Phase*180/Math.PI,CurveKind.Real=>s.Value.Real,CurveKind.Imaginary=>s.Value.Imaginary,_=>s.Magnitude}));
                plot.Series.Add(series);
            }
            RealModalPlot=plot;
        }
        Changed(nameof(RealModalPlot));
    }
}
