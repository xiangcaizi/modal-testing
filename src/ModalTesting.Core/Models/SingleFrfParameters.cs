namespace ModalTesting.Core.Models;

/// <summary>Algebraic equivalents for one receptance. Never refits, normalizes, or splits participation factors.</summary>
public sealed record SingleFrfParameter(int Number, double FrequencyHz, double DampingRatio,
    double ResidueReal, double ResidueImaginary, double? ContributionPerKg,
    double? MassKg, double? DampingNsPerM, double? StiffnessNPerM, string Interpretation, string Status)
{
    public double DampingPercent => 100 * DampingRatio;
}

public static class SingleFrfParameters
{
    public static IReadOnlyList<SingleFrfParameter> Calculate(AdvancedModalResult result, MeasurementDefinition definition, SingleModalResultKind? kind = null)
    {
        var rows = result.ParametersFor(kind ?? result.CurrentResult);
        var coefficients = rows.Select(p => -2 * (2 * Math.PI * p.FrequencyHz) * Math.Sqrt(1 - p.DampingRatio * p.DampingRatio) * p.ResidueImaginary).ToArray();
        var scale = coefficients.Select(Math.Abs).DefaultIfEmpty().Max();
        return rows.Select((p, i) =>
        {
            var w = 2 * Math.PI * p.FrequencyHz;
            var a = coefficients[i];
            var real = Math.Abs(p.ResidueReal) <= 1e-8 * Math.Abs(p.ResidueImaginary);
            var meaning = Relationship(definition);
            var status = !real ? "复数留数不能换算为实数 m、c、k" : a == 0 ? "本次拟合贡献为零，无法确定有限等效参数" : "可换算";
            double? mass = null, damping = null, stiffness = null;
            if (real && a != 0)
            {
                var m = 1 / a; var c = 2 * p.DampingRatio * w / a; var k = w * w / a;
                if (new[] { a, m, c, k }.All(double.IsFinite))
                {
                    mass = m; damping = c; stiffness = k;
                    if (Math.Abs(a) < scale * 1e-10) status = "贡献接近零，等效参数对误差敏感";
                    if (meaning == "测点等效参数" && a < 0) { meaning = "带符号数学等效参数"; status = "贡献为负，请复核方向、标定及模型适用性"; }
                }
                else status = "超出有限数值范围";
            }
            return new SingleFrfParameter(p.Number, p.FrequencyHz, p.DampingRatio, p.ResidueReal, p.ResidueImaginary,
                real && double.IsFinite(a) ? a : null, mass, damping, stiffness, meaning, status);
        }).ToArray();
    }

    public static string Relationship(MeasurementDefinition definition)
    {
        var a = definition.Response; var b = definition.Excitation;
        if (string.IsNullOrWhiteSpace(a.Code) || string.IsNullOrWhiteSpace(b.Code) || a.Direction == MeasurementDirection.Unknown || b.Direction == MeasurementDirection.Unknown)
            return "数学等效参数（测量关系未确认）";
        return a.Code == b.Code && a.Direction == b.Direction &&
            (a.XMetres is null || b.XMetres is null || a.XMetres == b.XMetres && a.YMetres == b.YMetres && a.ZMetres == b.ZMetres)
            ? "测点等效参数" : "带符号传递等效参数";
    }
}
