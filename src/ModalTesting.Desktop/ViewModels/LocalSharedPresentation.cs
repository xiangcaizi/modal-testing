using System.Globalization;
using ModalTesting.Core.Models;

namespace ModalTesting.Desktop.ViewModels;

// Local fits retain their own relative real-shape and parameter semantics in the shared viewer.
internal static class LocalSharedPresentation
{
    internal static ModalPlotMode Mode(SharedModeRow row) => new(row.Number, row.Number.ToString(CultureInfo.InvariantCulture), row.FrequencyHz, row.Mode.DampingRatio);
    internal static ModalPlotSnapshot CreateSnapshot(SharedModalResult result) => new("local-shared:" + result.Input.Fingerprint,
        result.Input.MinimumHz, result.Input.MaximumHz, "局部共同拟合", result.Input.Channels.Select((input, index) =>
            new ModalPlotChannel(input.Definition, CommonModalSnapshot.Point(input.Definition.Response), CommonModalSnapshot.Point(input.Definition.Excitation),
                input.Samples, result.Channels[index].Samples, result.Channels[index].RelativeError)).ToArray());
}
