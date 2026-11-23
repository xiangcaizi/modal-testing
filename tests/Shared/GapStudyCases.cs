namespace ModalTesting.TestSupport;

public sealed record GapStudyCase(string Name, VectorFitCase Input)
{
    public static readonly int[] Seeds = [840019, 840061];
    public static IReadOnlyList<GapStudyCase> Validation { get; } = [
        new("gap-close-pair", new(new("gap-close-pair", [146,146.7,267], [.012,.013,.021], [1,-.7,.4]), "valley", [])),
        new("gap-close-weak", new(new("gap-close-weak", [91,91.6,214,339], [.018,.0185,.02,.019], [1,-.04,.7,-.3]), "shelf", [1])),
        new("gap-close-damping", new(new("gap-close-damping", [176,177.2,298], [.009,.055,.02], [1,-.7,.4]), "humps", [])),
        new("gap-three", new(new("gap-three", [112,112.6,113.4,281], [.011,.012,.014,.018], [1,-.65,.45,-.4]), "tilt", [])),
        new("gap-weak-low", new(new("gap-weak-low", [63,168,245,343], [.014,.019,.021,.017], [.03,1,-.6,.35]), "shelf", [0])),
        new("gap-weak-high", new(new("gap-weak-high", [51,141,229,327], [.018,.015,.021,.014], [.8,-.4,1,.03]), "humps", [3])),
        new("gap-noise", new(new("vf-noise", [],[],[]), "tilt", [])),
        new("gap-coherent", new(new("gap-coherent", [],[],[], Interference:true), "shelf", []))
    ];
}
