using ModalTesting.Core.Models;

namespace ModalTesting.Desktop.ViewModels;
public sealed record VersionCandidateDisplayRow(string Key, double FrequencyHz, string Orders, string StatusA, string StatusB, string Detail);
public sealed partial class MainWindowViewModel
{
    private bool versionDisplayAllOrders;
    private VersionCandidateDisplayRow? versionDisplaySelection;
    public bool VersionDisplayAllOrders { get => versionDisplayAllOrders; set { if (!IsBusy && Set(ref versionDisplayAllOrders, value)) RefreshVersionDisplayRows(); } }
    public IReadOnlyList<VersionCandidateDisplayRow> VersionDisplayRows { get; private set; } = [];
    public VersionCandidateDisplayRow? VersionDisplaySelection
    {
        get => versionDisplaySelection;
        set { if (!IsBusy && (value is null || VersionDisplayRows.Contains(value)) && Set(ref versionDisplaySelection, value)) Changed(nameof(VersionDisplayDetail)); }
    }
    public string VersionDisplayDetail => versionDisplaySelection?.Detail ?? "选择一行查看完整依据；默认按原扫描的匹配链汇总，链不等同于已确认的物理模态。";
    public string VersionAOrigin => VersionOrigin("A", versionA);
    public string VersionBOrigin => VersionOrigin("B", versionB);
    private static string VersionOrigin(string side, ModalAnalysisVersion? v) => v is null ? $"历史 {side}：未选择" :
        $"历史 {side} · {v.Method} · {v.MinimumHz:G6}—{v.MaximumHz:G6} Hz · " + (v.Single is { } single ? single.ResultOrigin + "参数与曲线" : v.Snapshot.AdvancedSharedModal?.Refinement is not null ? "精修参数与曲线" : v.Modes.Count == 0 ? "仅扫描" : "原重构参数与曲线");
    private static string ChangeDetail(VersionCandidateChange r) => $"{r.Order} 阶 · {r.FrequencyHz:G8} Hz · {r.Key}\nA {r.StatusA}（{(r.SelectedA ? "已提交" : "未提交")}）：{r.ReasonA}\nB {r.StatusB}（{(r.SelectedB ? "已提交" : "未提交")}）：{r.ReasonB}";
    private void RefreshVersionDisplayRows()
    {
        var roots = versionA?.Single is { } scan ? SingleScanDiagnostics.ChainRoots(scan) : new Dictionary<string, string>();
        if (versionDisplayAllOrders)
            VersionDisplayRows = VersionCandidateRows.Select(r => new VersionCandidateDisplayRow(r.Key, r.FrequencyHz, r.Order.ToString(), r.StatusA, r.StatusB, ChangeDetail(r))).ToArray();
        else
            VersionDisplayRows = versionCandidateChanges.GroupBy(r => roots[r.Key]).Where(g => !versionChangesOnly || g.Any(r => r.Changed)).Select(g =>
            {
                var ordered = g.OrderBy(r => r.Order).ToArray(); var latest = ordered[^1];
                string Summary(Func<VersionCandidateChange, string> state) => string.Join(" / ", ordered.GroupBy(state).Select(s => $"{s.Key} {s.Count()}"));
                return new VersionCandidateDisplayRow(g.Key, latest.FrequencyHz, $"{ordered.Length} 阶", Summary(r => r.StatusA), Summary(r => r.StatusB),
                    $"匹配链 {g.Key} · {ordered.Count(r => r.Changed)} 个阶次候选变化 / 共 {ordered.Length} 个。\n\n" + string.Join("\n\n", ordered.Select(ChangeDetail)));
            }).ToArray();
        versionDisplaySelection = VersionDisplayRows.FirstOrDefault(r => r.Key == versionDisplaySelection?.Key) ?? VersionDisplayRows.FirstOrDefault();
        Changed(nameof(VersionDisplayRows)); Changed(nameof(VersionDisplaySelection)); Changed(nameof(VersionDisplayDetail)); Changed(nameof(VersionAOrigin)); Changed(nameof(VersionBOrigin));
    }
}
