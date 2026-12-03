using ModalTesting.Core.Models;
using ModalTesting.Numerics.ModalFitting;
using ModalTesting.Storage.Exports;

namespace ModalTesting.Desktop.ViewModels;

public sealed record SharedRefinementRow(string Key, double BeforeHz, double AfterHz, double BeforeDampingPercent, double AfterDampingPercent);
public sealed record SharedRefinementErrorRow(string Name, double BeforePercent, double AfterPercent);
public sealed partial class MainWindowViewModel
{
    private bool sharedNoiseAssumptionsConfirmed;
    private string sharedNoiseUnavailable = "请先提交共享极点重构。";
    public bool SharedNoiseAssumptionsConfirmed
    {
        get => sharedNoiseAssumptionsConfirmed;
        set { if (!IsBusy && Set(ref sharedNoiseAssumptionsConfirmed, value)) { RefineSharedNoiseCommand.Refresh(); RefreshSharedRealCommands(); } }
    }
    public string SharedNoiseEvidence { get; private set; } = "请先提交共享极点重构。";
    public IReadOnlyList<SharedRefinementRow> SharedRefinementRows => AdvancedSharedModal?.Refinement is not { } r ? [] :
        r.Data.Poles.Select((p, i) => new SharedRefinementRow(p.OriginalKey, AdvancedSharedModal.Scan.SelectedPoles[i].FrequencyHz, p.FrequencyHz,
            100 * AdvancedSharedModal.Scan.SelectedPoles[i].DampingRatio, 100 * p.DampingRatio)).ToArray();
    public IReadOnlyList<SharedRefinementErrorRow> SharedRefinementErrors => AdvancedSharedModal?.Refinement is not { } r ? [] :
        r.RelativeErrors.Select((e, i) => new SharedRefinementErrorRow(AdvancedSharedModal.Input.Channels[i].Definition.Name,
            100 * AdvancedSharedModal.Channels[i].RelativeError!.Value, 100 * e)).ToArray();
    public string SharedRefinementSummary => AdvancedSharedModal?.Refinement is not { } r ?
        (AdvancedSharedModal?.Scan.Selected.Count > 0 ? "已有共同极点重构，可选择精修方式。" + (sharedNoiseUnavailable.Length > 0 ? "\n噪声加权不可用：" + sharedNoiseUnavailable : "\n噪声加权须先核对上方依据与适用条件。") : "尚未精修。先提交共同极点重构，再选择精修方式。") :
        $"{(r.Data.Weighting == SharedRefinementWeighting.H1OutputNoise ? "H1 噪声加权精修（对角近似）" : "等通道精修")} · {r.Data.Iterations} 次迭代 · " +
        (r.Data.Stop switch { SharedRefinementStop.Converged => "满足数值停止条件", SharedRefinementStop.Boundary => "触及局部边界，需复核", SharedRefinementStop.NoProgress => "未找到进一步下降，需复核", _ => "达到迭代上限，需复核" }) +
        $"\n相同权重下的复数相对误差：{100 * r.BeforeWeightedError:G5}% → {100 * r.AfterWeightedError:G5}%。下表另列原始尺度的逐响应误差。" +
        "\n原始扫描、稳定性依据及重构保留。精修结果未重新扫描，不继承原极点的稳定结论；误差下降不等于测量精度提高。";
    public RelayCommand RefineSharedEqualCommand { get; private set; } = null!;
    public RelayCommand RefineSharedNoiseCommand { get; private set; } = null!;
    public RelayCommand CancelSharedRefinementCommand { get; private set; } = null!;
    public RelayCommand ClearSharedRefinementCommand { get; private set; } = null!;
    public RelayCommand ExportSharedRefinementCommand { get; private set; } = null!;
    private bool CanRefineShared => !IsBusy && !SharedScanPending && !CommonSelectionPending && SharedSearch.Error.Length == 0 && AdvancedSharedModal is { } r && r.Scan.Selected.Count is >= 1 and <= 8 && (long)r.Input.Channels.Count * r.Scan.Band.Count <= 40_000;
    private void InitializeSharedRefinement()
    {
        RefineSharedEqualCommand = new(() => _ = RefineSharedAsync(SharedRefinementWeighting.EqualChannel), () => CanRefineShared);
        CancelSharedRefinementCommand = new(CancelSharedModal, () => IsBusy && sharedCancellation is not null);
        RefineSharedNoiseCommand = new(() => _ = RefineSharedAsync(SharedRefinementWeighting.H1OutputNoise), () => CanRefineShared && SharedNoiseAssumptionsConfirmed && sharedNoiseUnavailable.Length == 0);
        ClearSharedRefinementCommand = new(() =>
        {
            var r = AdvancedSharedModal!;
            AdvancedSharedModal = new(r.Input, r.Channels, r.Consistency, currentResult: r.CurrentResult == CommonModalResultKind.RealModal ? CommonModalResultKind.RealModal : CommonModalResultKind.Original, realRefinement: r.RealRefinement?.Data);
            var confirmed = sharedNoiseAssumptionsConfirmed;
            RestoreSharedRefinement();sharedNoiseAssumptionsConfirmed=confirmed;Changed(nameof(SharedNoiseAssumptionsConfirmed));
            Changed(nameof(AdvancedSharedModal));RebuildSharedAdvancedPlots();RefreshSharedAdvancedCommands();RefreshCommonCurrent();
            MarkProjectChanged();
        }, () => !IsBusy && AdvancedSharedModal?.Refinement is not null);
        ExportSharedRefinementCommand = new(() =>
        {
            SelectedExportSource = ExportSources.Single(s => s.Kind == ExportSource.AdvancedSharedModes);
            ShowExportDiagnostics = true; SelectedExportContent = ExportContents.Single(c => c.Kind == ExportContent.RefinementParameters); SelectedTab = 6;
        }, () => !IsBusy && AdvancedSharedModal?.Refinement is not null);
    }
    public async Task RefineSharedAsync(SharedRefinementWeighting weighting, CancellationToken token = default)
    {
        if (IsBusy || SharedScanPending || CommonSelectionPending || AdvancedSharedModal is not { } baseline) return;
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(token); sharedCancellation = cancel;
        try
        {
            var settings = SharedSearch.Read();
            IsBusy = true; ErrorMessage = ""; StatusText = "正在精修共同频率、阻尼与逐响应留数…";
            var confirmed = SharedNoiseAssumptionsConfirmed;
            var progress = new Progress<int>(i => { if (ReferenceEquals(sharedCancellation, cancel)) StatusText = $"参数精修：迭代 {i}/{SharedModalRefinement.MaximumBoundedIterations}，可取消…"; });
            var result = await Task.Run(() => SharedModalRefiner.Refine(baseline, weighting, confirmed, cancel.Token, progress, settings), cancel.Token);
            cancel.Token.ThrowIfCancellationRequested(); RestoreSharedAdvanced(result.WithCurrentResult(CommonModalResultKind.ComplexRefinement)); CommonWorkflowStep=2; MarkProjectChanged(); StatusText = "精修完成。请复核前后参数及曲线，按 Ctrl+S 保存。";
        }
        catch (OperationCanceledException) { StatusText = "已取消精修，原分析和已有精修结果保留。"; }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or ArithmeticException) { ErrorMessage = "无法精修：" + e.Message; }
        finally { sharedCancellation = null; IsBusy = false; RefreshSharedAdvancedCommands(); }
    }
    private void RestoreSharedRefinement()
    {
        RestoreRefinementReview();
        sharedNoiseAssumptionsConfirmed = (AdvancedSharedModal?.CurrentResult == CommonModalResultKind.RealModal ? AdvancedSharedModal.RealRefinement : AdvancedSharedModal?.Refinement)?.Data.AssumptionsConfirmed ?? false;
        sharedNoiseUnavailable = "请先提交共同极点重构。"; SharedNoiseEvidence = sharedNoiseUnavailable;
        if (AdvancedSharedModal is { } r)
        {
            try { SharedNoiseEvidence = new SharedRefinementWeights(r.Input, SharedRefinementWeighting.H1OutputNoise).Evidence; sharedNoiseUnavailable = ""; }
            catch (ArgumentException e) { SharedNoiseEvidence = sharedNoiseUnavailable = e.Message; }
        }
        foreach (var name in new[] { nameof(SharedNoiseAssumptionsConfirmed), nameof(SharedNoiseEvidence), nameof(SharedRefinementSummary), nameof(SharedRefinementRows), nameof(SharedRefinementErrors) }) Changed(name);
        RefreshSharedRefinementCommands();
    }
    private void RefreshSharedRefinementCommands()
    { RefineSharedEqualCommand?.Refresh(); RefineSharedNoiseCommand?.Refresh(); CancelSharedRefinementCommand?.Refresh(); ClearSharedRefinementCommand?.Refresh(); ExportSharedRefinementCommand?.Refresh(); RefreshSharedRealCommands(); }
}
