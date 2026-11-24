namespace ModalTesting.Core.Models;

/// <summary>A row from the currently adopted result, shared by the screen and export.</summary>
public sealed record CurrentModalParameter(int Number, string PoleKey, int SourceOrder, double FrequencyHz,
    double DampingRatio, double ResidueReal, double ResidueImaginary)
{
    public double DampingPercent => DampingRatio * 100;
}
