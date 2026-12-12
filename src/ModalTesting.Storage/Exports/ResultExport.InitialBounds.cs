using ModalTesting.Core.Models;
namespace ModalTesting.Storage.Exports;
public sealed partial class ResultExport
{
    private static readonly string[] InitialBoundsHeaders = ["initial_minimum_frequency_hz", "initial_maximum_frequency_hz", "initial_minimum_damping_percent", "initial_maximum_damping_percent"];
    private static object?[] InitialBoundsValues(RealModalBounds b) => [b.MinimumFrequencyHz, b.MaximumFrequencyHz, 100 * b.MinimumDampingRatio, 100 * b.MaximumDampingRatio];
}
