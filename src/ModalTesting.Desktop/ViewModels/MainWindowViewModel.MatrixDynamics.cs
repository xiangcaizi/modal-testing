using ModalTesting.Core.Models;
using ModalTesting.Numerics.ModalFitting;
using ModalTesting.Storage.Exports;
using OxyPlot;
using OxyPlot.Axes;
using OxyPlot.Legends;
using OxyPlot.Series;

namespace ModalTesting.Desktop.ViewModels;
public sealed partial class MainWindowViewModel
{
    private bool matrixDynamicsExpanded;
    private MatrixModalParameter? matrixDynamicsMode;
    public MatrixRealModalFit? MatrixDynamics => Polyreference?.RealModal;
    public bool MatrixDynamicsExpanded { get=>matrixDynamicsExpanded; set=>Set(ref matrixDynamicsExpanded,value); }
    public IReadOnlyList<MatrixModalParameter> MatrixDynamicsModes => MatrixDynamics?.Parameters.OrderBy(p=>p.Number).ToArray()??[];
    public MatrixModalParameter? MatrixDynamicsMode
    {
        get=>matrixDynamicsMode;
        set { if(value is not null && MatrixDynamicsModes.Contains(value) && Set(ref matrixDynamicsMode,value)) Changed(nameof(MatrixDynamicsModeDetail)); }
    }
    public string MatrixDynamicsModeDetail => MatrixDynamicsMode is not { } p || MatrixDynamics is not { } model ? "选择一阶查看刚度、阻尼和方向分量。" :
        $"模态 {p.Number} · 阻尼系数 {p.DampingNsPerM:G7} N·s/m · 刚度 {p.StiffnessNPerM:G7} N/m\n"+
        string.Join("   ",p.Shape.Select((v,i)=>$"{model.Input.Layout.Rows[i].Label}：{v:G6}"));
    public string MatrixDynamicsInputStatus
    {
        get
        {
            if(Polyreference?.Reconstruction is not { } fit) return "先计算所选共同模态，再拟合耦合动力学参数。";
            try { MatrixRealModalFit.ValidateInput(fit); }
            catch(ArgumentException e) { return e.Message; }
            return $"已提交 {fit.Selected.Count} 个模态 · {fit.Scan.Input.Layout.Rows.Count} 个自由度 · {fit.Scan.Input.MinimumHz:G6}—{fit.Scan.Input.MaximumHz:G6} Hz";
        }
    }
    public string MatrixDynamicsSummary => MatrixDynamics is not { } model ? "" :
        $"{model.Parameters.Count} 个共同实模态 · 整矩阵误差 {model.RelativeError:P2} · "+(model.NeedsReview?"需复核，可导出":"当前拟合条件满足");
    public string MatrixDynamicsReview => MatrixDynamics is not { } m ? "" :
        $"迭代 {m.Data.Iterations} 次 · {m.StopLabel} · 输入互易差异 {m.ReciprocityError:P2}\n"+
        string.Join("\n",m.RelativeErrors.Select((e,c)=>$"{m.Input.Measurements[c].Definition.Name}：{(e is null?"输入为零，相对误差不可用":e.Value.ToString("P3"))}"))+
        (m.ReviewReasons.Count==0?"":"\n"+string.Join("\n",m.ReviewReasons));
    public PlotModel? MatrixDynamicsPlot { get; private set; }
    public RelayCommand OpenMatrixDynamicsCommand { get; private set; } = null!;
    public RelayCommand FitMatrixDynamicsCommand { get; private set; } = null!;
    public RelayCommand ExportMatrixDynamicsCommand { get; private set; } = null!;
    public RelayCommand ClearMatrixDynamicsCommand { get; private set; } = null!;
    private bool CanFitMatrixDynamics
    {
        get
        {
            if(IsBusy || PolySettingsChanged || CommonSelectionPending || MatrixSearch.Error.Length > 0 || Polyreference?.Reconstruction is not { } fit) return false;
            try { MatrixRealModalFit.ValidateInput(fit); return true; } catch(ArgumentException) { return false; }
        }
    }
    private void InitializeMatrixDynamics()
    {
        OpenMatrixDynamicsCommand=new(()=>MatrixDynamicsExpanded=true,()=>!IsBusy && Polyreference?.Reconstruction is not null);
        FitMatrixDynamicsCommand=new(()=>_ = FitMatrixDynamicsAsync(),()=>CanFitMatrixDynamics);
        ClearMatrixDynamicsCommand=new(() =>
        {
            var result = Polyreference!;
            Polyreference = new(result.Scan, result.Reconstruction);
            Changed(nameof(Polyreference)); RefreshMatrixDynamics(); RebuildPolyFit(); RefreshPolyreferenceCommands();
            RefreshCommonCurrent(); MarkProjectChanged(); ErrorMessage = "";
            StatusText = "已移除耦合实模态精修；原重构和待计算设置保留。";
        }, () => !IsBusy && MatrixDynamics is not null);
        ExportMatrixDynamicsCommand=new(()=>
        {
            if (SelectCommonResult(CommonModalResultKind.RealModal)) PrepareCommonExport();
        },()=>!IsBusy && UsePolyreference && MatrixDynamics is not null);
    }
    public async Task FitMatrixDynamicsAsync(CancellationToken token=default)
    {
        if(IsBusy || PolySettingsChanged || CommonSelectionPending || Polyreference is not { Reconstruction: { } baseline } result) return;
        using var cancel=CancellationTokenSource.CreateLinkedTokenSource(token);sharedCancellation=cancel;
        try
        {
            var settings=MatrixSearch.ReadMatrix();
            IsBusy=true;ErrorMessage="";StatusText="正在联合拟合耦合实模态…";RefreshMatrixDynamics();
            var progress=new Progress<int>(i=> { if(ReferenceEquals(sharedCancellation,cancel)) StatusText=$"耦合动力学拟合：迭代 {i}/{MatrixRealModalFit.MaximumIterations}…"; });
            var fit=await Task.Run(()=>MatrixRealModalFitter.Fit(baseline,cancel.Token,progress,settings,result.RealModal),cancel.Token);
            cancel.Token.ThrowIfCancellationRequested();
            RestorePolyreference(new(result.Scan,baseline,fit.Data,CommonModalResultKind.RealModal),restoreSettings:false);MatrixDynamicsExpanded=true;CommonWorkflowStep=2;
            MarkProjectChanged();StatusText=MatrixDynamicsSummary;
        }
        catch(OperationCanceledException) { StatusText="已取消耦合动力学拟合，原结果保留。"; }
        catch(Exception e) when(e is ArgumentException or ArithmeticException or MathNet.Numerics.NonConvergenceException)
        { ErrorMessage="无法拟合耦合动力学："+e.Message; }
        finally { sharedCancellation=null;IsBusy=false;RefreshPolyreferenceCommands();RefreshMatrixDynamics(); }
    }
    private void RefreshMatrixDynamics()
    {
        matrixDynamicsMode=MatrixDynamicsModes.FirstOrDefault(p=>p.Number==matrixDynamicsMode?.Number)??MatrixDynamicsModes.FirstOrDefault();
        if(Polyreference is null) matrixDynamicsExpanded=false;
        foreach(var name in new[]{nameof(MatrixDynamics),nameof(MatrixDynamicsModes),nameof(MatrixDynamicsMode),nameof(MatrixDynamicsModeDetail),
            nameof(MatrixDynamicsExpanded),nameof(MatrixDynamicsInputStatus),nameof(MatrixDynamicsSummary),nameof(MatrixDynamicsReview)}) Changed(name);
        OpenMatrixDynamicsCommand?.Refresh();FitMatrixDynamicsCommand?.Refresh();ExportMatrixDynamicsCommand?.Refresh();ClearMatrixDynamicsCommand?.Refresh();
        RebuildMatrixDynamicsPlot();
    }
    private void RebuildMatrixDynamicsPlot()
    {
        MatrixDynamicsPlot=null;
        if(MatrixDynamics is { } fit && PolyCell is { } cell && cell.Index<fit.Input.Values.Count)
        {
            var plot=new PlotModel { Title=cell.Reference+" → "+cell.Response,TitleFontSize=14,DefaultFont="Microsoft YaHei UI" };
            plot.Axes.Add(new ModalPlotAxis { Position=AxisPosition.Bottom,Title="频率 (Hz)" });
            plot.Axes.Add(new ModalPlotAxis { Position=AxisPosition.Left,Title=PolyCurve=="相位"?"相位 (°)":PolyCurve+" (m/N)" });
            var measured=new LineSeries { Title="实测" };var fitted=new LineSeries { Title="实模态",LineStyle=LineStyle.Dash };
            ModalResultPlots.ConfigureTracker(measured, PolyCurve); ModalResultPlots.ConfigureTracker(fitted, PolyCurve);
            for(var k=0;k<fit.Input.Frequencies.Count;k++)
            {
                var f=fit.Input.Frequencies[k];measured.Points.Add(new(f,ModalCurveValue(fit.Input.Values[cell.Index][k],PolyCurve)));
                fitted.Points.Add(new(f,ModalCurveValue(fit.Samples[cell.Index][k],PolyCurve)));
            }
            plot.Series.Add(measured);plot.Series.Add(fitted);plot.Legends.Add(new Legend());MatrixDynamicsPlot=plot;
        }
        Changed(nameof(MatrixDynamicsPlot));
    }
    public bool IsMatrixDynamicsExport => exportSource?.Kind==ExportSource.MatrixDynamics;
    private string MatrixDynamicsExportSummary => MatrixDynamics is not { } fit ? "尚无耦合动力学结果。" :
        MatrixDynamicsSummary+"\n每阶按最强测量自由度归一，质量、阻尼、刚度须与参与矩阵一起使用。\n"+
        (exportContent.Kind==ExportContent.DynamicsPackage?"模型包包含中文表格、全部组合的复数频响及 MATLAB/Python 重构与状态矩阵示例。":
        EnglishDynamicsTable?"英文列名及程序状态，SI 单位。":"中文表格，SI 单位。")+
        (fit.NeedsReview?"\n"+string.Join("；",fit.ReviewReasons):"");
}
