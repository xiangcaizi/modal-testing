using ModalTesting.Core.Models;
using ModalTesting.Numerics.ModalFitting;

namespace ModalTesting.Desktop.ViewModels;
public sealed partial class MainWindowViewModel
{
    public SingleScanDiagnostics? SingleDiagnostics { get; private set; }
    public IReadOnlyList<SingleScanChain> SingleDiagnosticRows => SingleDiagnostics?.Chains ?? [];
    public string SingleDiagnosticSummary => SingleDiagnostics is not { } d ? "扫描后显示候选生成、跨阶稳定和质量评估情况。" :
        $"扫描 {AdvancedModal!.Orders.Count} 个阶次 · {AdvancedModal.Poles.Count} 个有效极点 / {d.Chains.Count} 条匹配链；" +
        $"{d.Chains.Count(c => c.StableComparisons >= AdvancedModal.Options.StableTransitions)} 条达到跨阶稳定次数，{d.Chains.Count(c => c.Stage == "满足推荐")} 条满足质量推荐。\n" +
        $"扫描失败 {d.FailedOrders} 阶，逐阶重构不可用 {d.FailedEstimates} 阶。链数不代表真实模态数；实测数据无法由这些计数断定漏了几个模态。";
    public string SingleContinuationHint => SingleScanPending || SingleCandidatePolicyPending ? "参数或推荐规则有未应用修改，先完成扫描/评估。" : SingleDiagnostics is not { } d ? "先完成高级扫描和候选评估。" :
        !d.CanContinue ? d.ContinuationUnavailable : $"末阶有 {d.Chains.Count(c => c.Frontier)} 条链已通过部分连续质量检查，可续扫到 {AdvancedModal!.Options.MaximumOrder + 2} 阶。原勾选、重构与精修保留；新推荐需你主动应用。";
    public RelayCommand ContinueSingleScanCommand { get; private set; } = null!;
    private bool CanContinueSingleScan => !IsBusy && HasAdvancedScan && !SingleScanPending && !SingleCandidatePolicyPending && SingleDiagnostics?.CanContinue == true;
    private void InitializeSingleScanDiagnostics() => ContinueSingleScanCommand = new(() => _ = ContinueSingleScanAsync(), () => CanContinueSingleScan);
    private void NotifySingleDiagnostics()
    {
        Changed(nameof(SingleDiagnostics)); Changed(nameof(SingleDiagnosticRows)); Changed(nameof(SingleDiagnosticSummary)); Changed(nameof(SingleContinuationHint));
        ContinueSingleScanCommand?.Refresh();
    }
    public async Task ContinueSingleScanAsync(CancellationToken token = default)
    {
        if (!CanContinueSingleScan || AdvancedModal is not { } baseline) return;
        var checkedKeys = AdvancedRows.Where(r => r.Included).Select(r => r.Pole.Key).ToHashSet();
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(token); advancedCancellation = cancel;
        try
        {
            IsBusy = true; ErrorMessage = ""; var transfer = CurrentSignalTransfer;
            var result = await Task.Run(() => AdvancedModalIdentifier.ContinueSingleScan(baseline, transfer, cancel.Token), cancel.Token);
            cancel.Token.ThrowIfCancellationRequested(); RestoreAdvanced(result);
            foreach (var row in AdvancedRows) row.Included = checkedKeys.Contains(row.Pole.Key);
            RefreshAnalysisState(); MarkProjectChanged();
            StatusText = $"已续扫到 {result.Options.MaximumOrder} 阶，推荐依据已更新；原勾选、重构及精修保留。可保留新版本对照，再决定是否重新选择。";
        }
        catch (OperationCanceledException) { StatusText = "已取消续扫，原扫描与结果保留。"; }
        catch (Exception e) when (e is ArgumentException or ArithmeticException or InvalidOperationException) { ErrorMessage = "无法续扫：" + e.Message; }
        finally { advancedCancellation = null; IsBusy = false; RefreshAdvancedCommands(); }
    }
}
