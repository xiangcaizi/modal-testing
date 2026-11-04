namespace ModalTesting.Core.Units;

/// <summary>Units declared by CMP files; modal shape coefficients are retained unchanged.</summary>
public sealed record CmpUnitSystem
{
    private CmpUnitSystem(string identifier, string label, double massScale, double stiffnessScale, double locationScale)
    {
        Identifier = identifier;
        Label = label;
        MassScaleToKg = massScale;
        StiffnessScaleToNewtonsPerMetre = stiffnessScale;
        LocationScaleToMetres = locationScale;
    }

    public string Identifier { get; }
    public string Label { get; }
    public double MassScaleToKg { get; }
    public double StiffnessScaleToNewtonsPerMetre { get; }
    public double LocationScaleToMetres { get; }

    public static CmpUnitSystem Metric { get; } = new("METRIC", "公制（kg、N/m、mm）", 1, 1, 0.001);
    public static CmpUnitSystem Imperial { get; } = new("IMPERIAL", "英制（lb、lbf/in、in）", 0.45359237, 4.4482216152605 / 0.0254, 0.0254);
    public static IReadOnlyList<CmpUnitSystem> All { get; } = Array.AsReadOnly(new[] { Metric, Imperial });
    public static CmpUnitSystem? Parse(string identifier) => identifier switch
    {
        "METRIC" => Metric,
        "IMPERIAL" => Imperial,
        _ => null
    };
}
