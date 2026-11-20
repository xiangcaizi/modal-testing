using System.Globalization;
using ModalTesting.Core.Models;
using ModalTesting.Numerics.ModalFitting;
using OxyPlot;
using OxyPlot.Series;

namespace ModalTesting.Desktop.ViewModels;

public sealed partial class MainWindowViewModel
{
    private string sharedMinimumMac="0.95",sharedMaximumOrderError="10";
    private AdvancedPoleRow? sharedCandidate;
    private SharedModePair? sharedPair;
    public SharedModePair? SharedPair {get=>sharedPair;set{if(value is not null && SharedModePairs.Contains(value) && Set(ref sharedPair,value))Changed(nameof(SharedPairDetail));}}
    public string SharedPairDetail => SharedPair is not { } p ? "至少重构两个极点后可比较。" : $"{p.FirstHz:G7} / {p.SecondHz:G7} Hz：{p.Reason}。";
    public string SharedMinimumMac {get=>sharedMinimumMac;set{if(!IsBusy && Set(ref sharedMinimumMac,value)) RefreshSharedAdvancedCommands();}}
    public string SharedMaximumOrderError {get=>sharedMaximumOrderError;set{if(!IsBusy && Set(ref sharedMaximumOrderError,value)) RefreshSharedAdvancedCommands();}}
    public AdvancedPoleRow? SharedCandidate {get=>sharedCandidate;set{if(!IsBusy && value is not null && SharedAdvancedRows.Contains(value) && Set(ref sharedCandidate,value)) { Changed(nameof(SharedCandidateDetail)); NotifySharedCandidateList(); RefreshSharedCandidateChannels(); if (SharedAdvancedModes.FirstOrDefault(p=>p.Key==value.Pole.Key) is { } mode) SharedAdvancedMode=mode; UpdatePoleHighlight(true); FocusSharedPoleCommand?.Refresh(); }}}
    public string SharedCandidateDetail => sharedCandidate is not { } r ? "选中一行查看完整判断依据；复选框决定重构选择。" :
        $"{r.Pole.FrequencyHz:G7} Hz · 阶次 {r.Pole.Order} · {r.Evidence}\n" + (r.Review is { } review ? DescribeCandidateReview(r, review) : r.Consistency is not { } e ? "此旧扫描尚未检查响应一致性；点击“重新评估候选”计算。" :
        $"通道均衡复 MAC：{r.MacText}；联合连续通过 {e.Consecutive} 次；有效响应 {e.SupportedResponses}；本阶最大通道误差 {(e.MaximumRelativeError is { } error ? error.ToString("P3") : "不可用")}。\n{e.Reason}") + (AdvancedSharedModal!.Scan.Selected.Any(p=>p.PoleKey==r.Pole.Key) ? "\n该极点属于已提交重构。" : "\n该极点尚未提交重构；当前重构曲线仍是上次结果。");
    public string SharedConsistencySummary => AdvancedSharedModal?.Consistency is not { } s ? "当前无响应一致性记录；旧结果不会自动标记为通过。" : s.Review is not null ? DescribeReviewSummary(s) : "旧规则（保存时的判断）：\n" +
         $"逐阶留数成功 {s.Estimates.Count(e=>e.Failure is null)} / {s.Estimates.Count} 阶；联合通过 {s.Evidence.Count(e=>e.Passed)} 个候选。\n" +
        $"已应用判据：复 MAC ≥ {s.Options.MinimumMac:G4}，相邻两阶的最大通道误差均 ≤ {s.Options.MaximumRelativeError:P1}，均至少 2 个有效响应。与频率/阻尼同时满足后，推荐需连续 {s.Input.Options.StableTransitions} 次通过。\n" +
        "有效响应：该模态的留数峰值估计至少达到通道峰值的 0.01%，且达到最强均衡分量的 1%。高 MAC 只说明分布相关，不能证明模态真实或测点充分。";
    public IReadOnlyList<SharedModePair> SharedModePairs {get;private set;}=[];
    public string SharedSelectionConsistencyWarning
    {
        get
        {
            if(AdvancedSharedModal is not { } r || r.Scan.Selected.Count==0)return "";
            if(r.Consistency is null)return "已提交重构尚未检查响应一致性。";
            var keys=r.Scan.Selected.Select(p=>p.PoleKey).ToHashSet();var count=r.Consistency.Review is { } review ? review.Evidence.Count(e=>keys.Contains(e.PoleKey) && e.Status!=SharedCandidateStatus.Recommended) : r.Consistency.Evidence.Count(e=>keys.Contains(e.PoleKey) && e.Consecutive<r.Input.Options.StableTransitions);
            return count==0 ? "已提交的极点均满足已应用的推荐条件，仍需复核测量质量。" : $"已提交的 {count} 个极点未达到已应用的推荐条件；人工选择已保留，请逐项复核依据。";
        }
    }
    public RelayCommand AssessSharedConsistencyCommand {get;private set;}=null!;
    private SharedConsistencyOptions ParseSharedConsistencyOptions()
    {
        var options=new SharedConsistencyOptions(double.Parse(sharedMinimumMac,CultureInfo.InvariantCulture),double.Parse(sharedMaximumOrderError,CultureInfo.InvariantCulture)/100, Review:new(NoiseAssumptionsConfirmed:sharedCandidateNoiseConfirmed));
        options.Validate();return options;
    }
    public async Task AssessSharedConsistencyAsync(CancellationToken token=default)
    {
        if(IsBusy || AdvancedSharedModal is not { } scan)return;
        using var cancel=CancellationTokenSource.CreateLinkedTokenSource(token);sharedCancellation=cancel;
        var selection=SharedAdvancedRows.Where(r=>r.Included).Select(r=>r.Pole.Key).ToHashSet();
        try
        {
            var options=ParseSharedConsistencyOptions();IsBusy=true;ErrorMessage="";StatusText="正在检查已保存扫描的逐阶响应分量…";
            var result=await Task.Run(()=>AdvancedModalIdentifier.AssessSharedConsistency(scan,options,cancel.Token),cancel.Token);
            cancel.Token.ThrowIfCancellationRequested();RestoreSharedAdvanced(result);
            foreach(var row in SharedAdvancedRows)row.Included=selection.Contains(row.Pole.Key);
            MarkProjectChanged();StatusText="响应一致性检查完成；原极点及已提交重构保持，候选推荐可重新计算。";
        }
        catch(OperationCanceledException){StatusText="已取消一致性检查，原结果保留。";}
        catch(Exception e) when(e is ArgumentException or FormatException or OverflowException){ErrorMessage="无法检查响应一致性："+e.Message;}
        finally{sharedCancellation=null;IsBusy=false;RefreshSharedAdvancedCommands();}
    }
    private void RestoreSharedConsistencyFields(AdvancedSharedModalResult? result)
    {
        sharedCandidateFilter="全部";
        sharedCandidateAllOrders=false;
        InitializeSharedCandidateChains();
        sharedCandidateNoiseConfirmed=result?.Consistency?.Review?.Options.NoiseAssumptionsConfirmed ?? false;
        sharedCandidate=SharedAdvancedRows.FirstOrDefault(r=>r.Included) ?? SharedAdvancedRows.OrderByDescending(r=>r.Review?.Status==SharedCandidateStatus.Recommended).ThenByDescending(r=>r.Pole.Consecutive).ThenByDescending(r=>r.Pole.Order).FirstOrDefault();
        if(result?.Consistency is { } c){sharedMinimumMac=c.Options.MinimumMac.ToString("G8",CultureInfo.InvariantCulture);sharedMaximumOrderError=(100*c.Options.MaximumRelativeError).ToString("G8",CultureInfo.InvariantCulture);}
        else {sharedMinimumMac="0.95";sharedMaximumOrderError="10";}
    }
    private void RefreshSharedConsistencyView()
    {
        SharedModePairs=AdvancedSharedModal is { } result ? SharedModalConsistency.CompareSelected(result) : [];
        sharedPair=SharedModePairs.FirstOrDefault();
        if(SharedAdvancedStabilityPlot is { } plot && AdvancedSharedModal?.Consistency is { } consistency)
        {
            var passed=consistency.Review is { } review ? review.Evidence.Where(e=>e.Status==SharedCandidateStatus.Recommended).Select(e=>e.PoleKey).ToHashSet() : consistency.Evidence.Where(e=>e.Passed).Select(e=>e.PoleKey).ToHashSet();
            var series=new ScatterSeries{Title=consistency.Review is null ? "旧规则通过" : "满足推荐",MarkerType=MarkerType.Diamond,MarkerSize=5,MarkerFill=OxyColors.Transparent,MarkerStroke=OxyColor.Parse("#145E84"),MarkerStrokeThickness=2};
            foreach(var p in AdvancedSharedModal.Scan.Poles.Where(p=>passed.Contains(p.Key)))series.Points.Add(new(p.FrequencyHz,p.Order));
            plot.Series.Add(series);
        }
        RefreshSharedCandidateChannels();
        NotifySharedCandidateList();
        foreach(var name in new[]{nameof(SharedCandidateFilter),nameof(FilteredSharedAdvancedRows),nameof(SharedCandidateFilterSummary),nameof(SharedCandidateNoiseConfirmed),nameof(SharedCandidateLegend)})Changed(name);
        foreach(var name in new[]{nameof(SharedMinimumMac),nameof(SharedMaximumOrderError),nameof(SharedCandidate),nameof(SharedCandidateDetail),nameof(SharedConsistencySummary),nameof(SharedModePairs),nameof(SharedPair),nameof(SharedPairDetail),nameof(SharedSelectionConsistencyWarning)})Changed(name);
    }
}
