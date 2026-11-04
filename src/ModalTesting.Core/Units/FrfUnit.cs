namespace ModalTesting.Core.Units;

public enum FrfQuantity
{
    DisplacementPerForce,
    VelocityPerForce,
    AccelerationPerForce
}

/// <summary>A response/force unit. Changing response quantity requires a separate operation.</summary>
public sealed record FrfUnit
{
    private FrfUnit(string symbol, FrfQuantity quantity, string siSymbol, double scaleToSi)
    {
        Symbol = symbol;
        Quantity = quantity;
        SiSymbol = siSymbol;
        ScaleToSi = scaleToSi;
    }

    public string Symbol { get; }
    public FrfQuantity Quantity { get; }
    public string SiSymbol { get; }
    public double ScaleToSi { get; }

    public static FrfUnit MetresPerNewton { get; } = new("m/N", FrfQuantity.DisplacementPerForce, "m/N", 1);
    public static FrfUnit MillimetresPerNewton { get; } = new("mm/N", FrfQuantity.DisplacementPerForce, "m/N", 1e-3);
    public static FrfUnit MicrometresPerNewton { get; } = new("μm/N", FrfQuantity.DisplacementPerForce, "m/N", 1e-6);
    public static FrfUnit InchesPerPoundForce { get; } = new("in/lbf", FrfQuantity.DisplacementPerForce, "m/N", 0.0254 / 4.4482216152605);
    public static FrfUnit VelocityPerNewton { get; } = new("m/s/N", FrfQuantity.VelocityPerForce, "m/s/N", 1);
    public static FrfUnit AccelerationPerNewton { get; } = new("m/s²/N", FrfQuantity.AccelerationPerForce, "m/s²/N", 1);

    public static IReadOnlyList<FrfUnit> All { get; } = Array.AsReadOnly(new[]
    {
        MetresPerNewton, MillimetresPerNewton, MicrometresPerNewton,
        InchesPerPoundForce, VelocityPerNewton, AccelerationPerNewton
    });

    public static FrfUnit? Parse(string symbol) => symbol.Trim() switch
    {
        "m/N" => MetresPerNewton,
        "mm/N" => MillimetresPerNewton,
        "μm/N" or "µm/N" or "um/N" => MicrometresPerNewton,
        "in/lbf" => InchesPerPoundForce,
        "m/s/N" or "m/(s*N)" => VelocityPerNewton,
        "m/s²/N" or "m/s^2/N" or "m/(s^2*N)" => AccelerationPerNewton,
        _ => null
    };

    public override string ToString() => Symbol;
}
