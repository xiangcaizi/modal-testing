using ModalTesting.Core.Models;
using ModalTesting.Core.Units;

namespace ModalTesting.Numerics.ModalFitting;

/// <summary>Conservative magnitude-peak seeds. Original complex data is never smoothed for fitting.</summary>
public sealed class ModalCandidateFinder
{
    public const string Algorithm = JointFitAssessment.CandidateAlgorithm;
    public double[] Find(FrequencyResponse input, double minimumHz, double maximumHz, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(input); token.ThrowIfCancellationRequested();
        if (input.SourceUnit.Quantity != FrfQuantity.DisplacementPerForce || !double.IsFinite(minimumHz) || !double.IsFinite(maximumHz) ||
            minimumHz <= 0 || minimumHz >= maximumHz || minimumHz < input.MinimumFrequencyHz || maximumHz > input.MaximumFrequencyHz)
            throw new ArgumentException("自动推荐需要输入范围内的正频段及位移/力数据。");
        var samples = input.Samples.Where(s => s.FrequencyHz >= minimumHz && s.FrequencyHz <= maximumHz).ToArray();
        if (samples.Length is < 24 or > 20000) throw new ArgumentException("自动推荐需要 24—20000 个频点。");
        var scale = samples.Max(s => s.Magnitude);
        if (scale == 0) throw new ArgumentException("响应为零，无法推荐初值。");
        var raw = samples.Select(s => s.Magnitude / scale).ToArray();
        var smooth = (double[])raw.Clone();
        for (var i = 1; i < raw.Length - 1; i++) smooth[i] = (raw[i - 1] + 2 * raw[i] + raw[i + 1]) / 4;
        var differences = Enumerable.Range(1, raw.Length - 2).Select(i => Math.Abs(raw[i - 1] - 2 * raw[i] + raw[i + 1])).Order().ToArray();
        var threshold = Math.Max(.025, 6 * differences[differences.Length / 2]);
        var candidates = new List<double>();
        for (var i = 1; i < smooth.Length - 1; i++)
        {
            token.ThrowIfCancellationRequested();
            if (smooth[i] <= smooth[i - 1] || smooth[i] < smooth[i + 1]) continue;
            var end = i; while (end < smooth.Length - 2 && smooth[end + 1] == smooth[i]) end++;
            var peak = (i + end) / 2; var leftMin = smooth[peak]; var rightMin = smooth[peak];
            for (var k = i - 1; k >= 0 && smooth[k] <= smooth[peak]; k--) leftMin = Math.Min(leftMin, smooth[k]);
            for (var k = end + 1; k < smooth.Length && smooth[k] <= smooth[peak]; k++) rightMin = Math.Min(rightMin, smooth[k]);
            var prominence = smooth[peak] - Math.Max(leftMin, rightMin);
            var half = smooth[peak] - prominence / 2; var left = peak; var right = peak;
            while (left > 0 && smooth[left - 1] >= half) left--;
            while (right < smooth.Length - 1 && smooth[right + 1] >= half) right++;
            var rawLeft = peak; var rawRight = peak;
            while (rawLeft > 0 && raw[rawLeft - 1] >= half) rawLeft--;
            while (rawRight < raw.Length - 1 && raw[rawRight + 1] >= half) rawRight++;
            // At least three measured points across half prominence rejects isolated spikes.
            if (prominence >= threshold && right - left >= 2 && rawRight - rawLeft >= 2 && peak >= 2 && peak < smooth.Length - 2)
                candidates.Add(samples[peak].FrequencyHz);
            i = end;
        }
        if (candidates.Count < 2) throw new ArgumentException($"仅发现 {candidates.Count} 个可分辨候选峰；本页需要 2—4 阶。请使用单模态分析，或在有依据时手动设置重叠模态初值。未分辨到的峰不代表模态不存在。");
        if (candidates.Count > 4) throw new ArgumentException($"发现 {candidates.Count} 个候选峰，超过当前 4 阶上限，请缩小频段。噪声也可能产生候选。");
        var result = candidates.ToArray(); _ = MultiModeFitResult.SelectBand(input, minimumHz, maximumHz, result); return result;
    }
}
