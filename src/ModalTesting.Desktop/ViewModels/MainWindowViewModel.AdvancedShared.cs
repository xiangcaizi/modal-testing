using System.Globalization;
using ModalTesting.Core.Models;
using ModalTesting.Numerics.ModalFitting;
using ModalTesting.Storage.Exports;
using OxyPlot;
using OxyPlot.Axes;
using OxyPlot.Series;
using OxyPlot.Legends;

namespace ModalTesting.Desktop.ViewModels;

public sealed record SharedAdvancedChannelRow(string Name, double Scale, double? ErrorPercent);
public sealed record SharedComplexRow(string Point, double Real, double Imaginary, double Magnitude, double PhaseDegrees);

public sealed partial class MainWindowViewModel
{
    private bool useSharedAdvanced;
    private string sharedLowOrder = "4", sharedHighOrder = "24";
    private string sharedFrequencyTolerance = "1", sharedDampingTolerance = "10", sharedStableTransitions = "2";
    public string SharedFrequencyTolerance { get => sharedFrequencyTolerance; set { if (!IsBusy && Set(ref sharedFrequencyTolerance,value)) RefreshSharedAdvancedCommands(); } }
    public string SharedDampingTolerance { get => sharedDampingTolerance; set { if (!IsBusy && Set(ref sharedDampingTolerance,value)) RefreshSharedAdvancedCommands(); } }
    public string SharedStableTransitions { get => sharedStableTransitions; set { if (!IsBusy && Set(ref sharedStableTransitions,value)) RefreshSharedAdvancedCommands(); } }
    private MeasurementChoice? sharedAdvancedPoint;
    private ModalPole? sharedAdvancedMode;
    public bool UseSharedAdvanced
    {
        get => useSharedAdvanced;
        set
        {
            if (IsBusy || !Set(ref useSharedAdvanced,value)) return;
            usePolyreference = false; NotifyCommonMethod();
            if (value) { SharedSource = MultiSources[0]; UseSharedInputRange(); }
            Changed(nameof(UseSharedLocal)); Changed(nameof(SharedSources)); RefreshSharedCommands();
        }
    }
    public bool UseSharedLocal => !UseSharedAdvanced && !UsePolyreference;
    public string SharedLowOrder { get => sharedLowOrder; set { if (!IsBusy && Set(ref sharedLowOrder,value)) RefreshSharedAdvancedCommands(); } }
    public string SharedHighOrder { get => sharedHighOrder; set { if (!IsBusy && Set(ref sharedHighOrder,value)) RefreshSharedAdvancedCommands(); } }
    public AdvancedSharedModalResult? AdvancedSharedModal { get; private set; }
    public IReadOnlyList<AdvancedPoleRow> SharedAdvancedRows { get; private set; } = [];
    public IReadOnlyList<MeasurementChoice> SharedAdvancedPoints { get; private set; } = [];
    public IReadOnlyList<ModalPole> SharedAdvancedModes => AdvancedSharedModal?.Scan.SelectedPoles ?? [];
    public IReadOnlyList<SharedComplexRow> SharedComplexRows { get; private set; } = [];
    public IReadOnlyList<SharedAdvancedChannelRow> SharedAdvancedChannels => AdvancedSharedModal?.Channels.Select((c,i) =>
        new SharedAdvancedChannelRow(AdvancedSharedModal.Input.Channels[i].Definition.Name,c.Band.Max(p=>p.Magnitude),100*c.RelativeError)).ToArray() ?? [];
    public MeasurementChoice? SharedAdvancedPoint { get => sharedAdvancedPoint; set { if (!IsBusy && value is not null && SharedAdvancedPoints.Contains(value) && Set(ref sharedAdvancedPoint,value)) RebuildSharedAdvancedPlots(); } }
    public ModalPole? SharedAdvancedMode { get => sharedAdvancedMode; set { if (!IsBusy && value is not null && SharedAdvancedModes.Contains(value) && Set(ref sharedAdvancedMode,value)) RebuildSharedAdvancedPlots(); } }
    public PlotModel? SharedAdvancedStabilityPlot { get; private set; }
    public PlotModel? SharedAdvancedFitPlot { get; private set; }
    public PlotModel? SharedAdvancedResidualPlot { get; private set; }
    public string SharedAdvancedSummary => AdvancedSharedModal is not { } r ? "尚无共享极点扫描。" :
        $"已完成：{r.Channels.Count} 条响应 · 模型阶次 {r.Input.Options.MinimumOrder}—{r.Input.Options.MaximumOrder} · {r.Input.Options.MinimumHz:G8}—{r.Input.Options.MaximumHz:G8} Hz\n" +
        (r.EqualChannelError is { } error ? $"已重构 {r.Scan.Selected.Count} 个共同极点；各通道相对误差平方均值开方 {100*error:G5}%。" : "尚未提交重构。") +
        "\n各通道按自身最大幅值归一化后共同求解；噪声通道仍会影响识别，请检查逐点误差并取消勾选不合格响应后重扫。";
    public string SharedAdvancedSelection => $"待重构勾选 {SharedAdvancedRows.Count(r=>r.Included)} 个极点；已重构 {AdvancedSharedModal?.Scan.Selected.Count ?? 0} 个。推荐阈值：频率 {(AdvancedSharedModal?.Input.Options.FrequencyTolerance ?? .01):P2}、阻尼 {(AdvancedSharedModal?.Input.Options.DampingTolerance ?? .10):P1}，连续通过 {AdvancedSharedModal?.Input.Options.StableTransitions ?? 2} 次。";
    public string SharedAdvancedEvidence => AdvancedSharedModal is not { } r ? "" : string.Join("\n",r.Scan.Orders.Select(o=>
        $"阶次 {o.Order}：{(o.Failure ?? $"保留 {o.Poles.Count} 个极点，有效秩 {o.EffectiveRank}/{o.Order}，排除 {o.ExcludedPoles} 个根")}")) +
        "\n" + string.Join("\n",r.Channels.Select((c,i)=>$"{r.Input.Channels[i].Definition.Name}：" + (c.RelativeError is { } error ? $"复数相对误差 {error:P3}" + (error>.05 ? "（超过 5%，需复核）" : "") : "尚未重构"))) +
        "\n" + string.Join("\n",r.Scan.SelectedPoles.Select(p=>
        $"{p.FrequencyHz:G6} Hz：连续稳定 {p.Consecutive} 次；共振半宽内 {r.Scan.Band.Count(s=>Math.Abs(s.FrequencyHz-p.FrequencyHz)<=p.FrequencyHz*p.DampingRatio)} 个频点（少于 5 点时阻尼需复核）。" + (p.Consecutive<r.Input.Options.StableTransitions ? "未满足连续稳定次数。" : "") + (p.FrequencyHz-r.Scan.Band[0].FrequencyHz<2*p.FrequencyHz*p.DampingRatio || r.Scan.Band[^1].FrequencyHz-p.FrequencyHz<2*p.FrequencyHz*p.DampingRatio ? "靠近选段边界，共振两侧覆盖不足。" : ""))) +
        "\n" + string.Join("\n",measurements.Where(m=>r.Input.Channels.Any(c=>c.Definition.Id==m.Definition.Id)).SelectMany(m=>m.Data.SignalTransfer?.Spectrum.Warnings.Select(w=>m.Definition.Name+"："+w) ?? []));
    public RelayCommand ScanSharedAdvancedCommand { get; private set; } = null!;
    public RelayCommand SuggestSharedAdvancedCommand { get; private set; } = null!;
    public RelayCommand ReconstructSharedAdvancedCommand { get; private set; } = null!;
    public RelayCommand ClearSharedAdvancedCommand { get; private set; } = null!;
    public RelayCommand ExportSharedAdvancedCommand { get; private set; } = null!;
    public RelayCommand SharedInputRangeCommand { get; private set; } = null!;
    private void InitializeSharedAdvanced()
    {
        InitializeSharedPlots();
        InitializeSharedRefinement();
        ScanSharedAdvancedCommand = new(()=>_ = ScanSharedAdvancedAsync(),()=>CanFitShared && SharedInputError.Length == 0 && SharedSource.Kind==MultiModeSource.ImportedFrf);
        SuggestSharedAdvancedCommand = new(()=>
        { var keys=AdvancedModalIdentifier.SuggestShared(AdvancedSharedModal!); foreach(var row in SharedAdvancedRows) row.Included=keys.Contains(row.Pole.Key);
          StatusText=keys.Count==0 ? "没有满足当前推荐条件的候选。可筛选“待复核”，查看逐响应依据及局部曲线。" : $"已建议 {keys.Count} 个候选，请复核后提交重构。";
        },()=>!IsBusy && AdvancedSharedModal?.Consistency is not null);
        AssessSharedConsistencyCommand=new(()=>_ = AssessSharedConsistencyAsync(),()=>!IsBusy && AdvancedSharedModal is not null);
        ReconstructSharedAdvancedCommand = new(()=>_ = ReconstructSharedAdvancedAsync(),()=>!IsBusy && !SharedScanPending && AdvancedSharedModal is not null && SharedReconstructionError.Length == 0);
        ClearSharedAdvancedCommand = new(()=>{RestoreSharedAdvanced(null);MarkProjectChanged();},()=>!IsBusy && AdvancedSharedModal is not null);
        ExportSharedAdvancedCommand = new(()=>
        { SelectedExportSource=ExportSources.Single(s=>s.Kind==ExportSource.AdvancedSharedModes); ShowExportDiagnostics=false; SelectedExportContent=ExportContents.First(); SelectedTab=6; },()=>!IsBusy && AdvancedSharedModal is not null);
        SharedInputRangeCommand = new(UseSharedInputRange,()=>!IsBusy && SharedSelections.Any(s=>s.IsSelected));
    }
    private void UseSharedInputRange()
    {
        var ids=SharedSelections.Where(s=>s.IsSelected).Select(s=>s.Id).ToHashSet();
        var inputs=measurements.Where(m=>ids.Contains(m.Definition.Id)).Select(m=>m.Definition.Id==CurrentMeasurement?.Id ? Data : m.Data.Frf).OfType<FrequencyResponse>().ToArray();
        if(inputs.Length==0) return;
        var low=inputs.Max(r=>r.Samples.FirstOrDefault(p=>p.FrequencyHz>0).FrequencyHz); var high=inputs.Min(r=>r.MaximumFrequencyHz);
        if(low<=0 || high<=low) { ErrorMessage="所选频响没有共同的正频率范围。";return; }
        SharedMinimum=low.ToString("G8",CultureInfo.InvariantCulture);SharedMaximum=high.ToString("G8",CultureInfo.InvariantCulture);
    }
    public async Task ScanSharedAdvancedAsync(CancellationToken token=default)
    {
        if(IsBusy) return;
        using var cancel=CancellationTokenSource.CreateLinkedTokenSource(token); sharedCancellation=cancel;
        try
        {
            if(SharedSource.Kind!=MultiModeSource.ImportedFrf) throw new ArgumentException("请先将 H1 加入工程，再从当前频响项共同扫描。");
            var options=ParseSharedScanOptions();
            var consistencyOptions=ParseSharedConsistencyOptions();
            var snapshot=CaptureProject(); var ids=SharedSelections.Where(s=>s.IsSelected).Select(s=>s.Id).ToHashSet();
            var input=new AdvancedSharedModalInput(snapshot.Measurements.Where(m=>ids.Contains(m.Definition.Id)),options,SharedReferenceConfirmed);
            IsBusy=true;ErrorMessage="";StatusText="正在共同扫描各响应…";
            var result=await AdvancedModalIdentifier.ScanSharedAsync(input,cancel.Token,new Progress<int>(order=>
            {if(ReferenceEquals(sharedCancellation,cancel)) StatusText=$"扫描及响应一致性检查：当前模型阶次 {order}/{options.MaximumOrder}…";}),consistencyOptions);
            cancel.Token.ThrowIfCancellationRequested();RestoreSharedAdvanced(result);MarkProjectChanged();SelectedTab=7;StatusText="共享极点扫描完成；复核候选后重构。";
        }
        catch(OperationCanceledException){StatusText="已取消共同扫描，原结果保留。";}
        catch(Exception e) when(e is ArgumentException or FormatException or OverflowException){ErrorMessage="无法共同扫描："+e.Message;}
        finally{sharedCancellation=null;IsBusy=false;RefreshSharedAdvancedCommands();}
    }
    public async Task ReconstructSharedAdvancedAsync(CancellationToken token=default)
    {
        if(IsBusy || SharedScanPending || AdvancedSharedModal is not { } scan) return;
        using var cancel=CancellationTokenSource.CreateLinkedTokenSource(token);sharedCancellation=cancel;
        var keys=SharedAdvancedRows.Where(r=>r.Included).Select(r=>r.Pole.Key).ToArray();
        try
        {
            _ = AdvancedModalResult.ValidateSelection(scan.Scan, keys);
            IsBusy=true;ErrorMessage="";StatusText="正在按共同极点重构各响应…";
            var result=await Task.Run(()=>AdvancedModalIdentifier.ReconstructShared(scan,keys,cancel.Token),cancel.Token);
            cancel.Token.ThrowIfCancellationRequested();RestoreSharedAdvanced(result);CommonWorkflowStep=2;MarkProjectChanged();StatusText="逐响应重构完成，请复核误差、复留数及相对复分量，并保存工程。";
        }
        catch(OperationCanceledException){StatusText="已取消共同重构，原结果保留。";}
        catch(Exception e) when(e is ArgumentException or InvalidOperationException){ErrorMessage="无法共同重构："+e.Message;}
        finally{sharedCancellation=null;IsBusy=false;RefreshSharedAdvancedCommands();}
    }
    private void RestoreSharedAdvanced(AdvancedSharedModalResult? result)
    {
        AdvancedSharedModal=result; sharedCursorFrequency=null;
        RestoreSharedRefinement();
        if(result is not null)
        {
            useSharedAdvanced=true;sharedReferenceConfirmed=true;sharedSource=MultiSources[0];
            sharedMinimum=result.Input.Options.MinimumHz.ToString("G17",CultureInfo.InvariantCulture);sharedMaximum=result.Input.Options.MaximumHz.ToString("G17",CultureInfo.InvariantCulture);
            sharedLowOrder=result.Input.Options.MinimumOrder.ToString(CultureInfo.InvariantCulture);sharedHighOrder=result.Input.Options.MaximumOrder.ToString(CultureInfo.InvariantCulture);
        }
        else if (restoringProject) { sharedLowOrder = "4"; sharedHighOrder = "24"; }
        SharedAdvancedRows=CreateSharedCandidateRows(result);
        RestoreSharedConsistencyFields(result, preserveSettings: result is null && !restoringProject);
        SharedAdvancedPoints=result?.Input.Channels.Select(c=>new MeasurementChoice(c.Definition.Id,c.Definition.Name)).ToArray() ?? [];
        sharedAdvancedPoint=SharedAdvancedPoints.FirstOrDefault(p=>p.Id==sharedAdvancedPoint?.Id) ?? SharedAdvancedPoints.FirstOrDefault();
        sharedAdvancedMode=SharedAdvancedModes.FirstOrDefault(p=>p.Key==sharedAdvancedMode?.Key) ?? SharedAdvancedModes.FirstOrDefault();
        if (result is not null || restoringProject)
        {
            sharedFrequencyTolerance=((result?.Input.Options.FrequencyTolerance ?? .01)*100).ToString("G17",CultureInfo.InvariantCulture);
            sharedDampingTolerance=((result?.Input.Options.DampingTolerance ?? .10)*100).ToString("G17",CultureInfo.InvariantCulture);
            sharedStableTransitions=(result?.Input.Options.StableTransitions ?? 2).ToString(CultureInfo.InvariantCulture);
        }
        foreach(var n in new[]{nameof(SharedFrequencyTolerance),nameof(SharedDampingTolerance),nameof(SharedStableTransitions)}) Changed(n);
        SharedAdvancedStabilityPlot=result is null ? null : CreateAdvancedStabilityPlot(result.Scan);
        foreach(var name in new[]{nameof(AdvancedSharedModal),nameof(UseSharedAdvanced),nameof(UseSharedLocal),nameof(SharedSources),nameof(SharedReferenceConfirmed),nameof(SharedMinimum),nameof(SharedMaximum),nameof(SharedLowOrder),nameof(SharedHighOrder),nameof(SharedAdvancedRows),nameof(SharedAdvancedPoints),nameof(SharedAdvancedModes),nameof(SharedAdvancedChannels),nameof(SharedAdvancedPoint),nameof(SharedAdvancedMode),nameof(SharedAdvancedStabilityPlot),nameof(SharedAdvancedSummary),nameof(SharedAdvancedEvidence)}) Changed(name);
        RefreshSharedConsistencyView();
        RefreshSharedSelections(reset:result is not null || restoringProject);RebuildSharedAdvancedPlots();RefreshSharedAdvancedCommands();RefreshCommonCurrent();RefreshExportState();
    }
    private void RefreshSharedAdvancedCommands()
    {
        ValidateSharedDraftInput();
        RefreshSharedReconstructionInput();
        if(SharedAdvancedStabilityPlot is { } plot)
        {
            foreach(var old in plot.Series.Where(s=>s.Title=="已勾选").ToArray()) plot.Series.Remove(old);
            var selected=new ScatterSeries{Title="已勾选",MarkerType=MarkerType.Square,MarkerSize=6,MarkerFill=OxyColors.Transparent,MarkerStroke=OxyColor.Parse("#2458A6"),MarkerStrokeThickness=2};
            foreach(var row in SharedAdvancedRows.Where(r=>r.Included)) selected.Points.Add(new(row.Pole.FrequencyHz,row.Pole.Order));
            plot.Series.Add(selected);plot.InvalidatePlot(false);
        }
        Changed(nameof(SharedAdvancedSelection));
        NotifySharedCandidateList();
        RefreshSharedRefinementCommands(); RefreshCommonCommands();
        AssessSharedConsistencyCommand?.Refresh();ScanSharedAdvancedCommand?.Refresh();SuggestSharedAdvancedCommand?.Refresh();ReconstructSharedAdvancedCommand?.Refresh();ClearSharedAdvancedCommand?.Refresh();ExportSharedAdvancedCommand?.Refresh();SharedInputRangeCommand?.Refresh();
    }
    private void InvalidateAdvancedSharedIfChanged()
    {
        if(AdvancedSharedModal is not { } result || restoringProject) return;
        var current=measurements.Select(m=>m.Definition.Id==CurrentMeasurement?.Id ? new Measurement(CurrentMeasurement!,CaptureMeasurementData()) : m);
        if(!result.Input.Matches(current)) { InvalidateCommonInputConfirmation(1); RestoreSharedAdvanced(null); }
    }
    private void RebuildSharedAdvancedPlots()
    {
        SharedAdvancedFitPlot=SharedAdvancedResidualPlot=null;SharedComplexRows=[];
        if(AdvancedSharedModal is { } r && sharedAdvancedPoint is { } point)
        {
            var index=r.Input.Channels.ToList().FindIndex(c=>c.Definition.Id==point.Id);var channel=r.Channels[index];
            PlotModel Plot(bool residual)
            {
                var plot=new PlotModel{Title=point.Name+(residual ? " · 复数残差幅值" : " · 输入与共享极点重构"),TitleFontSize=14,DefaultFont="Microsoft YaHei UI",Background=OxyColors.White};
                plot.Axes.Add(new LinearAxis{Position=AxisPosition.Bottom,Title="频率 (Hz)"});plot.Axes.Add(new LinearAxis{Position=AxisPosition.Left,Title=residual ? "幅值 (m/N)" : SharedCurve == "相位" ? "相位 (°)" : SharedCurve + " (m/N)",StringFormat="G4"});
                void Add(string title,IEnumerable<FrfSample> values,OxyColor color){var series=new LineSeries{Title=title,Color=color,LineStyle=title=="重构" ? LineStyle.Dash : LineStyle.Solid};ModalResultPlots.ConfigureTracker(series,residual ? "残差幅值" : SharedCurve);foreach(var v in values)series.Points.Add(new(v.FrequencyHz,residual ? v.Magnitude : ModalCurveValue(v.Value,SharedCurve)));plot.Series.Add(series);}
                Add(residual ? "残差" : "输入",residual ? channel.ResidualSamples : channel.Band,OxyColor.Parse("#2458A6"));
                if(!residual){plot.Legends.Add(new Legend{LegendPosition=LegendPosition.TopRight});Add("重构",channel.Samples,OxyColor.Parse("#B76816"));}
                if(r.Refinement is { } refined)
                {
                    if(residual) plot.Legends.Add(new Legend{LegendPosition=LegendPosition.TopRight});
                    Add(residual ? "精修残差" : "精修", residual ? channel.Band.Select((s,k)=>new FrfSample(s.FrequencyHz,s.Value-refined.Samples[index][k].Value)) : refined.Samples[index], OxyColor.Parse("#7651A6"));
                }
                return plot;
            }
            SharedAdvancedFitPlot=Plot(false);if(channel.Selected.Count>0)SharedAdvancedResidualPlot=Plot(true);
            if(sharedAdvancedMode is { } mode && r.Shapes.FirstOrDefault(s=>s.PoleKey==mode.Key) is { } shape)
                SharedComplexRows=shape.Components.Select((v,i)=>new SharedComplexRow(PointText(r.Input.Channels[i].Definition.Response),v.Real,v.Imaginary,v.Magnitude,v.Phase*180/Math.PI)).ToArray();
        }
        UpdatePoleHighlight(true);
        UpdateSharedCursor();
        foreach(var name in new[]{nameof(SharedAdvancedFitPlot),nameof(SharedAdvancedResidualPlot),nameof(SharedComplexRows)}) Changed(name);
    }
}
