using System.ComponentModel;
using ModalTesting.Core.Models;

namespace ModalTesting.Desktop.ViewModels;

public sealed record SinglePolicyAuditRow(SinglePolicyComparison Comparison)
{
    public int Order => Comparison.Pole.Order;
    public string Frequency => Comparison.Pole.FrequencyHz.ToString("G6");
    public string Stability => $"{Comparison.Pole.Consecutive} 次";
    public string Strict => State(Comparison.Strict.Status);
    public string Noise => State(Comparison.Noise.Status);
    public string ModeRatio => Number(Comparison.Noise.Response?.ModalToNoiseRatio);
    public string ResidualRatio => Number(Comparison.Noise.Response?.ResidualToNoiseRatio);
    public string Overall => Number(Comparison.Strict.Response?.OrderRelativeError * 100) + " %";
    public static string Number(double? value) => value?.ToString("G5") ?? "不可用";
    public static string State(SharedCandidateStatus status) => status switch { SharedCandidateStatus.Recommended => "满足推荐", SharedCandidateStatus.NeedsReview => "待复核", _ => "不推荐" };
}

public sealed class SinglePolicyAuditModel(AdvancedModalResult scan, string focus) : INotifyPropertyChanged
{
    private SinglePolicyAuditRow? selected;
    public string Title => scan.Poles.FirstOrDefault(p => p.Key == focus) is { } p ? $"候选 {p.FrequencyHz:G6} Hz · 阶次 {p.Order} · 规则对照" : "候选规则对照";
    public string Applied => "当前采用：" + (scan.CandidateReview is { } review
        ? CandidatePolicyNames.Applied(review.Data.Options.NoiseAssumptionsConfirmed) : "旧扫描，尚未评估质量判据") +
        "。另一判据仅供比较；此窗口不切换判据、不改变勾选或已提交重构。";
    public string SelectedDecision => selected is not { Comparison: var c } ? "" :
        "所选阶次的当前判断：" + SinglePolicyAuditRow.State(scan.CandidateReview?.Data.Options.NoiseAssumptionsConfirmed == true ? c.Noise.Status : c.Strict.Status) +
        " · " + (scan.CandidateReview?.Data.Options.NoiseAssumptionsConfirmed == true ? CandidatePolicyNames.Overall : CandidatePolicyNames.Noise) + "仅供比较。";
    public string Status { get; private set; } = "正在准备两套规则的依据…";
    public IReadOnlyList<SinglePolicyAuditRow> Rows { get; private set; } = [];
    public SinglePolicyAuditRow? Selected { get => selected; set { selected = value; Changed(nameof(Selected)); Changed(nameof(Detail)); Changed(nameof(SelectedDecision)); } }
    public string Detail
    {
        get
        {
            if (selected is not { Comparison: var c }) return "选择一个阶次查看本阶和上一阶依据。";
            string Evidence(SingleCandidateEvidence? e)
            {
                if (e is null) return "无相邻前阶候选，不能累计推荐连续次数。";
                var r = e.Response;
                return $"整段误差 {SinglePolicyAuditRow.Number(r?.OrderRelativeError * 100)}%（整段重构误差判据需 ≤5%）。\n" +
                    $"模态/噪声 {SinglePolicyAuditRow.Number(r?.ModalToNoiseRatio)}（需 ≥5）；残差/噪声 {SinglePolicyAuditRow.Number(r?.ResidualToNoiseRatio)}（需 ≤2.5）。\n" +
                    $"噪声支持：{(r?.NoiseSupported == true ? "通过" : "未通过")}；幅值支持：{(r?.AmplitudeSupported == true ? "通过" : "未通过")}；分辨率：{(e.Resolved ? "满足" : "不足")}；两侧覆盖：{(e.BandCovered ? "完整" : "不足")}。\n" +
                    $"有效平均 {SinglePolicyAuditRow.Number(r?.EffectiveAverages)}；标准差下限 {SinglePolicyAuditRow.Number(r?.NoiseFloor)} m/N；扫描段 {r?.ClampedPoints ?? 0} 点应用下限。" +
                    (r is null ? "本阶重构不可用。" : r.NoiseUnavailable.Length > 0 ? "噪声依据不可用：" + r.NoiseUnavailable : "");
            }
            return $"本阶 {c.Pole.Order}\n{Evidence(c.Noise)}\n\n" +
                $"上一阶 {(c.Pole.PreviousIndex is null ? "—" : (c.Pole.Order - 2).ToString())}\n{Evidence(c.PreviousNoise)}\n\n" +
                $"{CandidatePolicyNames.Overall}：{SinglePolicyAuditRow.State(c.Strict.Status)}，推荐连续 {c.Strict.RecommendationConsecutive}/{scan.Options.StableTransitions} 次。\n{c.Strict.Reason}\n\n" +
                $"{CandidatePolicyNames.Noise}：{SinglePolicyAuditRow.State(c.Noise.Status)}，推荐连续 {c.Noise.RecommendationConsecutive}/{scan.Options.StableTransitions} 次。\n{c.Noise.Reason}";
        }
    }
    public async Task LoadAsync(CancellationToken token = default)
    {
        try
        {
            var audit = await Task.Run(() => SingleCandidatePolicyAudit.Create(scan, token), token);
            token.ThrowIfCancellationRequested();
            var byKey = audit.Rows.ToDictionary(r => r.Pole.Key); var chain = new List<SinglePolicyAuditRow>();
            if (!byKey.TryGetValue(focus, out var current)) throw new ArgumentException("原候选不在此扫描中。");
            while (current is not null)
            {
                chain.Add(new(current));
                current = current.Pole.PreviousIndex is { } i ? byKey.GetValueOrDefault($"{current.Pole.Order - 2}:{i}") : null;
            }
            Rows = chain.AsReadOnly(); Status = $"参数稳定需连续 {scan.Options.StableTransitions} 次比较。两套质量规则不是包含关系；满足推荐不证明真实模态。";
            Changed(nameof(Rows)); Selected = Rows.FirstOrDefault();
        }
        catch (OperationCanceledException) { Status = "已取消规则对照。"; }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or ArithmeticException) { Status = e.Message; }
        Changed(nameof(Status));
    }
    public event PropertyChangedEventHandler? PropertyChanged;
    private void Changed(string name) => PropertyChanged?.Invoke(this, new(name));
}
