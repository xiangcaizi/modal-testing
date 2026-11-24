using ModalTesting.Core.Models;

namespace ModalTesting.Desktop.ViewModels;

public static class CandidatePolicyNames
{
    public const string Overall = "整段重构误差判据";
    public const string Noise = "H1 局部噪声判据";
    public static string Applied(bool noise) => noise ? Noise : Overall;
}

public enum CandidateNextStep { Evidence, Review, Chain, Coverage, Resolution, Noise }

/// <summary>Navigation advice derived from saved evidence; never changes recommendation or selection.</summary>
public sealed record CandidateGuidance(string Reason, string Advice, CandidateNextStep Step, string? TargetKey)
{
    public string ActionLabel => Step switch
    {
        CandidateNextStep.Review => "重新评估候选",
        CandidateNextStep.Chain => "查看跨阶对照…",
        CandidateNextStep.Coverage => "检查频段覆盖…",
        CandidateNextStep.Resolution => "检查分辨率与平均次数…",
        CandidateNextStep.Noise => "检查 H1 与记录质量…",
        _ => "查看完整依据与曲线"
    };

    public static CandidateGuidance Create(ModalPole pole, SingleCandidateEvidence? current,
        SingleCandidateEvidence? previous, bool noise, int required)
    {
        if (current is null)
            return new("旧扫描尚无候选质量依据。", "主动重新评估后，再查看当前判据和主要原因。", CandidateNextStep.Review, pole.Key);
        if (current.Status == SharedCandidateStatus.Recommended)
            return new($"跨阶稳定及当前判据已连续满足 {current.RecommendationConsecutive} 次（要求 {required} 次）。",
                "可复核跨阶曲线，勾选后点击“计算所选模态”，再检查重构与精修结果。满足推荐不代表已选入或已确认真实模态。", CandidateNextStep.Chain, pole.Key);

        var evidence = new[] { (Value: current, Label: "本阶"), (Value: previous, Label: "上一阶") };
        CandidateGuidance? Find(Func<SingleCandidateEvidence, bool> failed, Func<SingleCandidateEvidence, string> reason,
            string advice, CandidateNextStep step)
        {
            foreach (var (value, label) in evidence)
                if (value is not null && failed(value)) return new(label + reason(value), advice, step, value.PoleKey);
            return null;
        }

        // Only the applied policy can contribute a rejection reason. The other policy remains comparison evidence.
        return Find(e => e.Response is null, _ => "重构不可用。", "查看该阶失败原因与完整依据，再检查扫描输入。", CandidateNextStep.Evidence)
            ?? Find(e => !e.BandCovered, _ => "候选两侧覆盖不足。", "检查对应候选所需频段及已有输入范围；现有数据不足时需返回来源。", CandidateNextStep.Coverage)
            ?? Find(e => !e.Resolved, _ => "共振带宽或局部频点不足。", "检查频点间隔与分段时长；更长分段可能减少平均次数，需同时评估。", CandidateNextStep.Resolution)
            ?? Find(e => e.Response?.AmplitudeSupported == false, _ => "模态分量幅值支持不足。", "结合局部曲线和跨阶变化检查候选，不能只凭整段拟合误差接受弱分量。", CandidateNextStep.Evidence)
            ?? (noise
                ? Find(e => e.Response is { } r && (r.NoiseUnavailable.Length > 0 || r.ModalToNoiseRatio is null || r.ResidualToNoiseRatio is null),
                    e => "噪声依据不可用：" + (e.Response!.NoiseUnavailable.Length > 0 ? e.Response.NoiseUnavailable : "局部噪声比缺失。"),
                    "核对 H1 自谱、互谱和平均来源；只有导入 FRF 时无法补出这些依据。", CandidateNextStep.Noise)
                    ?? Find(e => e.Response?.ModalToNoiseRatio < SharedCandidateReview.MinimumModalToNoise,
                        e => $"模态/噪声比 {e.Response!.ModalToNoiseRatio:G5}，低于 {SharedCandidateReview.MinimumModalToNoise}。",
                        "检查原记录背景、激励和重复测量条件；增加平均次数不保证弱模态可识别。", CandidateNextStep.Noise)
                    ?? Find(e => e.Response?.ResidualToNoiseRatio > SharedCandidateReview.MaximumResidualToNoise,
                        e => $"残差/噪声比 {e.Response!.ResidualToNoiseRatio:G5}，超过 {SharedCandidateReview.MaximumResidualToNoise}。",
                        "查看局部残差及候选数量，并检查输入质量与模型是否适合当前频段。", CandidateNextStep.Evidence)
                : Find(e => !e.OverallQualityPassed, e => $"整段重构误差 {100 * e.Response!.OrderRelativeError:G5}%，超过 5%。",
                    "查看完整阶次重构与残差，再检查频段及候选；这是逐阶估计，不是已提交重构。", CandidateNextStep.Evidence))
            ?? new(previous is null ? "缺少相邻前阶匹配，尚不能累计推荐次数。" :
                pole.Stability != PoleStability.FrequencyAndDamping ? "频率与阻尼尚未同时跨阶稳定。" :
                $"本阶与上一阶检查通过，但前序链尚未累计满足 {required} 次（当前 {current.RecommendationConsecutive} 次）。",
                "查看同链前序阶次及参数变化；单个阶次通过不能代替连续比较。", CandidateNextStep.Chain, pole.Key);
    }
}
