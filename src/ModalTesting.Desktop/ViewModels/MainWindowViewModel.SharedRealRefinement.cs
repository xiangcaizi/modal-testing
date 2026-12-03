using ModalTesting.Core.Models;
using ModalTesting.Numerics.ModalFitting;

namespace ModalTesting.Desktop.ViewModels;

public sealed partial class MainWindowViewModel
{
    private RelayCommand? refineSharedReal, refineSharedRealNoise, clearSharedReal, exportSharedReal;
    public RelayCommand RefineSharedRealCommand => refineSharedReal ??= new(() => _ = RefineSharedRealAsync(), () => CanRefineSharedReal);
    public RelayCommand RefineSharedRealNoiseCommand => refineSharedRealNoise ??= new(() => _ = RefineSharedRealAsync(SharedRefinementWeighting.H1OutputNoise),
        () => CanRefineSharedReal && SharedNoiseAssumptionsConfirmed && sharedNoiseUnavailable.Length == 0);
    public RelayCommand ClearSharedRealCommand => clearSharedReal ??= new(() =>
    {
        var r = AdvancedSharedModal!;
        AdvancedSharedModal = new(r.Input, r.Channels, r.Consistency, r.Refinement?.Data,
            r.CurrentResult == CommonModalResultKind.RealModal ? CommonModalResultKind.Original : r.CurrentResult);
        var confirmed = sharedNoiseAssumptionsConfirmed;
        RestoreSharedRefinement(); sharedNoiseAssumptionsConfirmed = confirmed; Changed(nameof(SharedNoiseAssumptionsConfirmed));
        Changed(nameof(AdvancedSharedModal)); RebuildSharedAdvancedPlots();
        RefreshSharedAdvancedCommands(); RefreshCommonCurrent(); MarkProjectChanged();
    }, () => !IsBusy && AdvancedSharedModal?.RealRefinement is not null);
    public RelayCommand ExportSharedRealCommand => exportSharedReal ??= new(() =>
    {
        if (SelectCommonResult(CommonModalResultKind.RealModal)) PrepareCommonExport();
    }, () => !IsBusy && AdvancedSharedModal?.RealRefinement is not null);
    private bool CanRefineSharedReal => !IsBusy && !SharedScanPending && !CommonSelectionPending && SharedRealSearch.Error.Length == 0 &&
        AdvancedSharedModal is { } r && r.Scan.Selected.Count is >= 1 and <= 8 && (long)r.Input.Channels.Count * r.Scan.Band.Count <= 40_000;
    public string SharedRealRunBlocker => SharedScanPending ? CommonScanNotice : CommonSelectionPending ? CommonSelectionNotice : SharedRealSearch.Error.Length > 0 ? SharedRealSearch.Error :
        AdvancedSharedModal?.Scan.Selected.Count is not (>= 1 and <= 8) ? "先计算 1—8 个所选共同模态。" :
        (long)AdvancedSharedModal.Input.Channels.Count * AdvancedSharedModal.Scan.Band.Count > 40_000 ? "精修最多处理 4 万个复数频点，请缩小频段。" : "";
    public string SharedRealSummary => AdvancedSharedModal?.RealRefinement is null ? "" : CommonModalSnapshot.From(AdvancedSharedModal.WithCurrentResult(CommonModalResultKind.RealModal)).Review;
    public async Task RefineSharedRealAsync(SharedRefinementWeighting weighting = SharedRefinementWeighting.EqualChannel, CancellationToken token = default)
    {
        if (IsBusy || SharedScanPending || CommonSelectionPending || AdvancedSharedModal is not { } baseline) return;
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(token); sharedCancellation = cancel;
        try
        {
            var settings = SharedRealSearch.Read(); var confirmed = SharedNoiseAssumptionsConfirmed;
            IsBusy = true; ErrorMessage = ""; StatusText = "正在精修共同频率、阻尼与各响应实数贡献…";
            var progress = new Progress<int>(i => { if (ReferenceEquals(sharedCancellation, cancel)) StatusText = $"共同实模态精修：迭代 {i}/{SharedModalRefinement.MaximumBoundedIterations}，可取消…"; });
            var result = await Task.Run(() => SharedModalRefiner.RefineReal(baseline, weighting, settings, confirmed, cancel.Token, progress), cancel.Token);
            cancel.Token.ThrowIfCancellationRequested(); RestoreSharedAdvanced(result); CommonWorkflowStep = 2; MarkProjectChanged();
            StatusText = "共同实模态精修完成，可查看曲线及导出当前参数。";
        }
        catch (OperationCanceledException) { StatusText = "已取消实模态精修，已有结果保留。"; }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or ArithmeticException) { ErrorMessage = "无法进行共同实模态精修：" + e.Message; }
        finally { sharedCancellation = null; IsBusy = false; RefreshSharedAdvancedCommands(); }
    }
    private void RefreshSharedRealCommands()
    {
        refineSharedReal?.Refresh(); refineSharedRealNoise?.Refresh(); clearSharedReal?.Refresh(); exportSharedReal?.Refresh();
        Changed(nameof(SharedRealRunBlocker)); Changed(nameof(SharedRealSummary));
    }
}
