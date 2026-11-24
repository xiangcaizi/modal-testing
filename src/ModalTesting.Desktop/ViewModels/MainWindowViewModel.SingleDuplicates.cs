using ModalTesting.Core.Models;

namespace ModalTesting.Desktop.ViewModels;

public sealed partial class MainWindowViewModel
{
    public bool CanReviewSingleDuplicateContext => CanSelectChain;
    public bool CanReviewSingleDuplicates => CanReviewSingleDuplicateContext && AdvancedRows.Count(r=>r.Included) is >=2 and <=16;
    public string SingleDuplicateSummary
    {
        get
        {
            if(!HasAdvancedScan) return "先完成阶次扫描。";
            if(SingleScanPending || SingleCandidatePolicyPending) return "参数或判据待应用，完成扫描/评估后再复核。";
            var keys=AdvancedRows.Where(r=>r.Included).Select(r=>r.Pole.Key).ToArray();
            if(keys.Length is <2 or >16) return "勾选 2—16 个候选后，可比较疑似重复的断链候选。";
            var count=SingleDuplicateCandidates.Find(AdvancedModal!,keys).Count;
            return count==0 ? "当前勾选未发现隔一个阶次的相近断链；这不等于已排除所有重复。" : $"当前勾选有 {count} 组相近断链，可比较保留方案；不会自动取消勾选。";
        }
    }
    public bool TryApplyDuplicateDraft(AdvancedModalResult scan, Guid measurementId, IReadOnlyList<string> expectedKeys, IReadOnlyList<string> replacement)
    {
        if(!CanReviewSingleDuplicateContext || !ReferenceEquals(AdvancedModal,scan) || CurrentMeasurement?.Id!=measurementId ||
            !AdvancedRows.Where(r=>r.Included).Select(r=>r.Pole.Key).ToHashSet().SetEquals(expectedKeys) || replacement.Count is <1 or >16 ||
            replacement.Distinct().Count()!=replacement.Count || replacement.Any(k=>!AdvancedRows.Any(r=>r.Pole.Key==k))) return false;
        var selected=replacement.ToHashSet();
        foreach(var row in AdvancedRows) row.Included=selected.Contains(row.Pole.Key);
        StatusText="复核方案已更新待重构勾选；原重构和精修保持。关闭复核后点击“计算所选模态”才会提交。";
        return true;
    }
}
