using System.Numerics;

namespace ModalTesting.Core.Models;

public enum CommonModalResultKind { Original, ComplexRefinement, RealModal }
public sealed record CommonModalParameter(int Number, string Key, double FrequencyHz, double DampingRatio,
    double? MassKg = null, double? DampingNsPerM = null, double? StiffnessNPerM = null, string Reference = "", string Normalization = "每阶参考分量为 +1；须与振型分量一起使用")
{
    public double DampingPercent => DampingRatio * 100;
    public Complex Pole => new(-2 * Math.PI * FrequencyHz * DampingRatio, 2 * Math.PI * FrequencyHz * Math.Sqrt(1 - DampingRatio * DampingRatio));
}
public sealed record CommonModalSearchInfo(string SeedSource, int Iterations, SharedRefinementStop Stop,
    double? InitialError, double FinalError, IReadOnlyList<RealModalBoundary> Boundaries);
public sealed record CommonModalContribution(int Number, Complex Residue, double? RealCoefficient = null);
public sealed record CommonModalComponent(int Number, string Response, string Reference, Complex Value)
{
    public double Real => Value.Real;
    public double Imaginary => Value.Imaginary;
    public double Magnitude => Value.Magnitude;
    public double? PhaseDegrees => Value.Magnitude == 0 ? null : Value.Phase * 180 / Math.PI;
}
public sealed record CommonModalChannel(MeasurementDefinition Definition, string Response, string Excitation, string Coordinates,
    IReadOnlyList<FrfSample> Input, IReadOnlyList<FrfSample> Samples, double? RelativeError,
    IReadOnlyList<CommonModalContribution> Contributions, double UpperResidual, double LowerResidual)
{
    public string Name => Definition.Name;
    public double? ErrorPercent => RelativeError * 100;
}

/// <summary>One immutable presentation/export projection of the selected, already computed model. No fitting occurs here.</summary>
public sealed partial class CommonModalSnapshot
{
    private CommonModalSnapshot(CommonModalResultKind kind, string fingerprint, string algorithm, double low, double high,
        IEnumerable<CommonModalParameter> modes, IEnumerable<CommonModalChannel> channels, IEnumerable<CommonModalComponent> components, string review, CommonModalSearchInfo? search = null)
    {
        Search = search; Kind = kind; Fingerprint = fingerprint; Algorithm = algorithm; MinimumHz = low; MaximumHz = high;
        Modes = Array.AsReadOnly(modes.ToArray()); Channels = Array.AsReadOnly(channels.ToArray()); Components = Array.AsReadOnly(components.ToArray()); Review = review;
    }
    public CommonModalResultKind Kind { get; }
    public bool IsSingleReferenceReal => Kind == CommonModalResultKind.RealModal && Algorithm == SharedModalRefinement.SharedRealAlgorithm;
    public string Label => Kind switch { CommonModalResultKind.ComplexRefinement => "共同复数精修", CommonModalResultKind.RealModal => IsSingleReferenceReal ? "共同实模态精修" : "耦合实模态精修", _ => "原重构" };
    public string Fingerprint { get; }
    public string Algorithm { get; }
    public double MinimumHz { get; }
    public double MaximumHz { get; }
    public string Review { get; }
    public CommonModalSearchInfo? Search { get; }
    public IReadOnlyList<CommonModalParameter> Modes { get; }
    public IReadOnlyList<CommonModalChannel> Channels { get; }
    public IReadOnlyList<CommonModalComponent> Components { get; }
    public static string Point(MeasurementPoint p) => p.Code + " · " + Direction(p.Direction);
    public static string Direction(MeasurementDirection direction) => direction switch
    { MeasurementDirection.PositiveX => "+X", MeasurementDirection.NegativeX => "−X", MeasurementDirection.PositiveY => "+Y", MeasurementDirection.NegativeY => "−Y", MeasurementDirection.PositiveZ => "+Z", MeasurementDirection.NegativeZ => "−Z", _ => "未知" };

    public static CommonModalSnapshot From(AdvancedSharedModalResult result)
    {
        if (result.Scan.Selected.Count == 0) throw new ArgumentException("请先计算所选共同模态。");
        if (result.CurrentResult == CommonModalResultKind.RealModal) return FromSharedReal(result);
        var refined = result.CurrentResult == CommonModalResultKind.ComplexRefinement ? result.Refinement! : null;
        var source = refined is null ? result.Scan.SelectedPoles.Select(p => new RefinedModalPole(p.Key, p.FrequencyHz, p.DampingRatio)).ToArray() : refined.Data.Poles.ToArray();
        var order = Enumerable.Range(0, source.Length).OrderBy(i => source[i].FrequencyHz).ToArray();
        var modes = order.Select((i, n) => new CommonModalParameter(n + 1, source[i].OriginalKey, source[i].FrequencyHz, source[i].DampingRatio)).ToArray();
        var channels = result.Channels.Select((c, i) => new CommonModalChannel(result.Input.Channels[i].Definition,
            Point(result.Input.Channels[i].Definition.Response), Point(result.Input.Channels[i].Definition.Excitation), "测量方向（保留正负号）", c.Band,
            refined?.Samples[i] ?? c.Samples, refined?.RelativeErrors[i] ?? c.RelativeError,
            Array.AsReadOnly(order.Select((j, n) => { var residue = refined?.Data.Channels[i].Residues[j] ?? c.Selected[j]; return new CommonModalContribution(n + 1, new(residue.Real, residue.Imaginary)); }).ToArray()),
            refined?.Data.Channels[i].UpperResidual ?? c.UpperResidual, refined?.Data.Channels[i].LowerResidual ?? c.LowerResidual)).ToArray();
        var components = new List<CommonModalComponent>();
        foreach (var m in modes)
        {
            var values = channels.Select(c => c.Contributions[m.Number - 1].Residue * SharedModalInput.Sign(c.Definition.Response.Direction) * SharedModalInput.Sign(c.Definition.Excitation.Direction)).ToArray();
            var anchor = Enumerable.Range(0, values.Length).OrderByDescending(i => values[i].Magnitude).ThenBy(i => channels[i].Response, StringComparer.Ordinal).First();
            for (var i = 0; i < values.Length; i++) components.Add(new(m.Number, PositivePoint(channels[i].Definition.Response), PositivePoint(channels[anchor].Definition.Response), values[anchor].Magnitude == 0 ? Complex.Zero : values[i] / values[anchor]));
        }
        var stop = refined?.Data.Stop switch { SharedRefinementStop.Converged => "满足数值停止条件", SharedRefinementStop.Boundary => "触及搜索边界", SharedRefinementStop.NoProgress => "未找到进一步下降", _ => "达到迭代上限" };
        var review = refined is null ? "原扫描和重构结果。" : $"{refined.Data.Iterations} 次迭代 · {stop}；{(refined.Data.Weighting == SharedRefinementWeighting.EqualChannel ? "等通道权重" : "H1 输出噪声权重")}；精修不继承原扫描的稳定性结论。";
        return new(result.CurrentResult, result.Input.Fingerprint, refined is null ? AdvancedSharedModalResult.Algorithm : refined.Data.Algorithm,
            result.Input.Options.MinimumHz, result.Input.Options.MaximumHz, modes, channels, components, review, refined is null ? null : new(
                refined.Data.SearchSettings?.SeedSource == ComplexModalSeedSource.PreviousComplex ? "previous" : "original",
                refined.Data.Iterations, refined.Data.Stop, refined.Data.InitialWeightedError ?? refined.BeforeWeightedError, refined.AfterWeightedError, refined.Boundaries));
    }
    private static string PositivePoint(MeasurementPoint p) => p.Code + " · +" + SharedModalInput.Axis(p.Direction);

    public static CommonModalSnapshot From(PolyreferenceAnalysis result)
    {
        var fit = result.Reconstruction ?? throw new ArgumentException("请先计算所选多参考模态。");
        var real = result.CurrentResult == CommonModalResultKind.RealModal ? result.RealModal! : null;
        var input = result.Scan.Input; var references = input.Layout.Columns.Count;
        var keys = real is null ? fit.Selected.Select(p => (p.Key, p.FrequencyHz, p.DampingRatio)).ToArray() : real.Data.Modes.Select(p => (Key: p.PoleKey, p.FrequencyHz, p.DampingRatio)).ToArray();
        var order = Enumerable.Range(0, keys.Length).OrderBy(i => keys[i].FrequencyHz).ToArray();
        var modes = order.Select((j, n) => { var p = real?.Parameters[j]; return new CommonModalParameter(n + 1, keys[j].Key, keys[j].FrequencyHz, keys[j].DampingRatio, p?.MassKg, p?.DampingNsPerM, p?.StiffnessNPerM, p?.Reference ?? ""); }).ToArray();
        var channels = input.Measurements.Select((measurement, c) => new CommonModalChannel(measurement.Definition,
            input.Layout.Rows[c / references].Label, input.Layout.Columns[c % references].Label, "统一正坐标（已按测量方向换号）",
            Array.AsReadOnly(input.Frequencies.Select((f, k) => new FrfSample(f, input.Values[c][k])).ToArray()),
            Array.AsReadOnly(input.Frequencies.Select((f, k) => new FrfSample(f, real?.Samples[c][k] ?? fit.Samples[c][k])).ToArray()),
            real is null ? fit.RelativeErrors[c] : real.RelativeErrors[c],
            Array.AsReadOnly(order.Select((j, n) =>
            {
                if (real is null) return new CommonModalContribution(n + 1, fit.Components[c / references][j] * fit.Selected[j].Participation[c % references]);
                var mode = real.Data.Modes[j]; var coefficient = Math.Pow(2 * Math.PI * mode.FrequencyHz, 2) * mode.StaticVector[c / references] * mode.StaticVector[c % references];
                return new CommonModalContribution(n + 1, new Complex(0, -coefficient / (2 * modes[n].Pole.Imaginary)), coefficient);
            }).ToArray()), real?.Data.UpperResiduals[c] ?? fit.UpperResiduals[c], real?.Data.LowerResiduals[c] ?? fit.LowerResiduals[c])).ToArray();
        var components = order.SelectMany((j, n) => input.Layout.Rows.Select((d, i) => new CommonModalComponent(n + 1, d.Label,
            real?.Parameters[j].Reference ?? input.Layout.Rows[Enumerable.Range(0, fit.Components.Count).MaxBy(k => fit.Components[k][j].Magnitude)].Label,
            real is null ? fit.RelativeComponent(j, i) : new Complex(real.Parameters[j].Shape[i], 0))));
        return new(result.CurrentResult, input.Fingerprint, real is null ? PolyreferenceModalResult.Algorithm : real.Data.Algorithm,
            input.MinimumHz, input.MaximumHz, modes, channels, components,
            real is null ? "原扫描和联合重构结果；重复组的单个分量不代表唯一物理振型。" : real.StopLabel + (real.NeedsReview ? "；" + string.Join("；", real.ReviewReasons) : "；当前拟合条件满足"), real is null ? null : new(
                real.Data.SearchSettings?.SeedSource == RealModalSeedSource.PreviousRealModal ? "previous" : "original",
                real.Data.Iterations, real.Data.Stop, real.Data.InitialRelativeError, real.RelativeError, real.Boundaries));
    }
}
