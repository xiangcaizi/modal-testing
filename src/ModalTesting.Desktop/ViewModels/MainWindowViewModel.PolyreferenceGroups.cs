using ModalTesting.Core.Models;

namespace ModalTesting.Desktop.ViewModels;

public sealed partial class MainWindowViewModel
{
    private PolyreferenceGroup? polyGroup;
    public IReadOnlyList<PolyreferenceGroup> PolyGroups => Polyreference?.Scan.Groups ?? [];
    public PolyreferenceGroup? PolyGroup
    {
        get => polyGroup;
        set
        {
            if (IsBusy || value is null || !PolyGroups.Contains(value) || !Set(ref polyGroup, value)) return;
            PolyCandidate = PolyCandidates.FirstOrDefault(r => value.Members.Contains(r.Pole.Key));
            RefreshPolyGroupView();
        }
    }
    public string PolyGroupSummary => Polyreference is null ? "扫描后查看重复/近重复组。" :
        "组判断来自已保存极点，不重新拟合。" +
        (PolyGroups.Count == 0 ? "当前没有达到重复组间距条件的候选；普通近频模态仍按各自稳定链复核。" :
        $"共 {PolyGroups.Count} 条跨次数组记录；每条对应一个次数下的分量组，记录数不是物理模态数。完整数值判据随扫描 CSV 导出。");
    public string PolyGroupDetail
    {
        get
        {
            if (PolyGroup is not { } g || Polyreference is not { } r) return "选择组查看完整依据；整组勾选仍需点击“计算所选模态”。";
            var selected = r.Reconstruction?.Selected.Select(p => p.Key).ToHashSet() ?? [];
            var selectedCount = g.Members.Count(selected.Contains);
            var fit = selectedCount == 0 ? "该次数组尚未提交重构。" : selectedCount < g.Members.Count ? "仅部分分量已重构，不能据此确认整组。" :
                $"整组分量已纳入当前联合重构；全部所选候选的最大逐格复数误差 {100 * r.Reconstruction!.RelativeErrors.Where(e => e is not null).DefaultIfEmpty().Max():G5}%。该误差并非此组单独贡献，也不是组稳定性判据。";
            return $"{g.Key} · {g.MinimumHz:G9}—{g.MaximumHz:G9} Hz · {g.Members.Count} 个候选，参与秩 {g.ParticipationRank}/{g.Members.Count}\n" +
                $"前次组 {g.PreviousKey ?? "无"}；频率变化 {g.FrequencyChange?.ToString("P4") ?? "不可用"} / {r.Scan.Options.FrequencyTolerance:P2}；阻尼变化 {g.DampingChange?.ToString("P4") ?? "不可用"} / {r.Scan.Options.DampingTolerance:P1}\n" +
                $"平均子空间重叠 {g.SubspaceOverlap?.ToString("G7") ?? "无区分力或不可用"} / {r.Scan.Options.ParticipationMacMinimum:G4}；频阻连续 {g.ParameterTransitions}，组联合连续 {g.StableTransitions}/{r.Scan.Options.StableTransitions}。\n{g.Reason}\n{fit}";
        }
    }
    public RelayCommand SelectPolyGroupCommand { get; private set; } = null!;
    private void InitializePolyGroups() => SelectPolyGroupCommand = new(SelectPolyGroup, () => !IsBusy && PolyGroup is not null);
    private void RefreshPolyGroupView()
    {
        foreach (var name in new[] { nameof(PolyGroups), nameof(PolyGroup), nameof(PolyGroupSummary), nameof(PolyGroupDetail) }) Changed(name);
        SelectPolyGroupCommand?.Refresh();
    }
    private HashSet<string> GroupChainMembers(PolyreferenceGroup group)
    {
        var map = PolyGroups.ToDictionary(g => g.Key);
        string Root(PolyreferenceGroup g) { while (g.PreviousKey is { } key && map.TryGetValue(key, out var parent)) g = parent; return g.Key; }
        var root = Root(group);
        return PolyGroups.Where(g => Root(g) == root).SelectMany(g => g.Members).ToHashSet();
    }
    private void SelectPolyGroup()
    {
        if (IsBusy || PolyGroup is not { } group) return;
        var chain = GroupChainMembers(group);
        if (PolyCandidates.Count(r => r.Included && !chain.Contains(r.Pole.Key)) + group.Members.Count > 32)
        { ErrorMessage = "整组加入后超过 32 个候选，请先减少其他勾选。"; return; }
        foreach (var row in PolyCandidates)
            if (chain.Contains(row.Pole.Key)) row.Included = group.Members.Contains(row.Pole.Key);
        ErrorMessage = ""; StatusText = "已勾选该次数整组并替换同组链的旧代表；请联合重构后复核逐格误差。";
    }
}
