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
    public RealModalBasisOption SelectedRealModalBasis { get => realModalBasis; set { if(!IsBusy && value is not null && RealModalBases.Contains(value) && Set(ref realModalBasis,value)) NotifyRealModal(); } }
    public RealModalBasis SelectedRealModalBasisKind { get=>realModalBasis.Kind; set { if(RealModalBases.FirstOrDefault(b=>b.Kind==value) is { } option) SelectedRealModalBasis=option; } }
    public bool RealModalReverseForce { get => realModalReverseForce; set { if(!IsBusy && Set(ref realModalReverseForce,value)) NotifyRealModal(); } }
    public bool HasRealModal => AdvancedModal?.RealModal is not null;
    public IReadOnlyList<RealModalParameter> RealModalParameters => AdvancedModal?.RealModal?.Parameters ?? [];
    public string RealModalConvention => realModalBasis.Kind==RealModalBasis.TransferUnitMass
        ? "传递频响的 m=1 kg 是归一化约定；必须连同参与系数使用，不能当作真实模态质量。"
        : "适用于同点、同方向测量；输出该测点的等效质量、刚度和阻尼系数。";
    public string RealModalState => AdvancedModal?.RealModal is not { } fit ? "使用已选模态作为初值，拟合频响实部与虚部。" :
        $"实模态已计算 · 复数误差 {100*fit.RelativeError:G4}%"+(fit.NeedsReview?" · 需复核，可导出":" · 当前拟合条件满足")+
        (fit.Data.Basis!=realModalBasis.Kind || fit.Data.ForcePolarity!=(realModalReverseForce?-1:1)?" · 设置已改，重新计算后生效":"");
    public string RealModalInterpretation => AdvancedModal?.RealModal?.Interpretation ?? "";
    public string RealModalVisibleConvention => AdvancedModal?.RealModal?.Interpretation ?? RealModalConvention;
    public string RealModalMassHeader => AdvancedModal?.RealModal?.Data.Basis == RealModalBasis.DrivingPoint ? "测点等效质量\nkg" : "归一化质量\nkg";
    public string RealModalDetails => AdvancedModal?.RealModal is not { } fit ? "" :
        string.Join("；",fit.ReviewReasons)+$"\n{fit.Data.Iterations} 次迭代；未加权复数最小二乘，U/L 为整条模型的残余项。结果复核来自同一批数据。";
    public PlotModel? RealModalPlot { get; private set; }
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
        FitRealModalCommand=new(()=>_ = FitRealModalAsync(),()=>CanRefineSingle);
        OpenRealModalFromExportCommand = new(() =>
        {
            RealModalNavigationRequested = true;
            ShowAnalysisResult(MultiModeSource.ImportedFrf, AnalysisFitKind.Advanced, updateDraft: false);
            Changed(nameof(RealModalNavigationRequested));
        }, () => !IsBusy && HasAdvancedReconstruction);
        ExportRealModalCommand=new(()=>
        {
            if(!PrepareDynamicsExport(false,true)) return;
            SelectedDynamicsResult=DynamicsResults.Single(r=>r.Kind==DynamicsResultSelection.RealModal);
        },()=>!IsBusy && HasRealModal);
    }
    public async Task FitRealModalAsync(CancellationToken token=default)
    {
        if(!CanRefineSingle || AdvancedModal is not { } baseline) return;
        using var cancel=CancellationTokenSource.CreateLinkedTokenSource(token);advancedCancellation=cancel;
        var basis=realModalBasis.Kind;var polarity=realModalReverseForce?-1:1;
        try
        {
            IsBusy=true;ErrorMessage="";NotifyRealModal();
            var progress=new Progress<int>(i=>{if(ReferenceEquals(advancedCancellation,cancel)) StatusText=$"实模态动力学拟合：第 {i} 次迭代…";});
            var fit=await Task.Run(()=>RealModalFitter.Fit(baseline,basis,polarity,cancel.Token,progress),cancel.Token);
            cancel.Token.ThrowIfCancellationRequested();
            RestoreAdvanced(new(baseline.Input,baseline.Options,baseline.Orders,baseline.Selected,baseline.UpperResidual,baseline.LowerResidual,
                baseline.Refinement?.Data,CurrentSignalTransfer,baseline.CandidateReview?.Data,baseline.RefinementAdopted,fit.Data));
            RefreshAnalysisState();MarkProjectChanged();StatusText=RealModalState;
        }
        catch(OperationCanceledException) { StatusText="已取消，已有结果保留。"; }
        catch(Exception e) when(e is ArgumentException or InvalidOperationException or ArithmeticException) { ErrorMessage="无法计算实模态："+e.Message; }
        finally { advancedCancellation=null;IsBusy=false;RefreshAdvancedCommands(); }
    }
    private void RestoreRealModal()
    {
        var data=AdvancedModal?.RealModal?.Data;
        realModalBasis=RealModalBases.Single(o=>o.Kind==(data?.Basis??RealModalBasis.TransferUnitMass));realModalReverseForce=data?.ForcePolarity==-1;
        Changed(nameof(SelectedRealModalBasis));Changed(nameof(RealModalReverseForce));NotifyRealModal();
    }
    private void NotifyRealModal()
    {
        foreach(var name in new[]{nameof(HasRealModal),nameof(RealModalParameters),nameof(RealModalState),nameof(RealModalConvention),nameof(RealModalInterpretation),nameof(RealModalVisibleConvention),nameof(RealModalMassHeader),nameof(RealModalDetails)}) Changed(name);
        Changed(nameof(SelectedRealModalBasisKind));
        FitRealModalCommand?.Refresh();ExportRealModalCommand?.Refresh();OpenRealModalFromExportCommand?.Refresh();RebuildRealModalPlot();
    }
    private void RebuildRealModalPlot()
    {
        RealModalPlot=null;
        if(AdvancedModal is { RealModal: { } fit } baseline)
        {
            var kind=AnalysisCurve.Kind;
            var plot=new PlotModel{Title="实测与实模态",TitleFontSize=13,DefaultFont="Microsoft YaHei UI",Background=OxyColors.White};
            plot.Legends.Add(new Legend{LegendPosition=LegendPosition.TopRight});
            plot.Axes.Add(new LinearAxis{Position=AxisPosition.Bottom,Title="频率 (Hz)"});
            plot.Axes.Add(new LinearAxis{Position=AxisPosition.Left,Title=kind==CurveKind.Phase?"相位 (°)":"位移/力 (m/N)"});
            foreach(var (name,points,color) in new[]{("实测",baseline.Band,OxyColor.Parse("#64748B")),("实模态",fit.Samples,OxyColor.Parse("#147D64"))})
            {
                var series=new LineSeries{Title=name,Color=color,StrokeThickness=1.5};
                foreach(var s in points) series.Points.Add(new(s.FrequencyHz,kind switch {CurveKind.Phase=>s.Magnitude==0?double.NaN:s.Value.Phase*180/Math.PI,CurveKind.Real=>s.Value.Real,CurveKind.Imaginary=>s.Value.Imaginary,_=>s.Magnitude}));
                plot.Series.Add(series);
            }
            RealModalPlot=plot;
        }
        Changed(nameof(RealModalPlot));
    }
}
