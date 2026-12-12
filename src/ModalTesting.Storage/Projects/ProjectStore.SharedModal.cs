using System.Numerics;
using ModalTesting.Core.Models;

namespace ModalTesting.Storage.Projects;

public sealed partial class ProjectStore
{
    private static SharedModalDocument? ToDocument(SharedModalResult? r) => r is null ? null : new(
        SharedModalResult.Algorithm, SharedModalResult.Normalization, r.Input.Source, r.Input.ReferenceConfirmed,
        r.Input.Channels.Select(c => c.Definition.Id).ToArray(), r.Input.Fingerprint, r.Input.MinimumHz, r.Input.MaximumHz,
        r.Input.InitialFrequencies.ToArray(), r.Modes.Select(m => new SharedPoleDocument(m.FrequencyHz, m.DampingRatio)).ToArray(),
        r.Channels.Select(c => new SharedChannelDocument(c.MeasurementId, c.Coefficients.ToArray(), c.Background.Real, c.Background.Imaginary)).ToArray(), r.Input.SearchSettings);
    private static void ValidateSharedModal(SharedModalDocument? r)
    {
        if (r is null) return;
        if (r.Algorithm != SharedModalResult.Algorithm || r.Normalization != SharedModalResult.Normalization || !r.ReferenceConfirmed || !Enum.IsDefined(r.Source) ||
            r.MeasurementIds is not { Length: >= 2 and <= SharedModalInput.MaximumChannels } || r.MeasurementIds.Distinct().Count() != r.MeasurementIds.Length ||
            r.InitialFrequencies is not { Length: >= 2 and <= 4 } || r.Modes is null || r.Modes.Length != r.InitialFrequencies.Length || r.Modes.Any(m => m is null) ||
            r.Channels is null || r.Channels.Length != r.MeasurementIds.Length || r.Channels.Any(c => c is null || c.Coefficients is null || c.Coefficients.Length != r.Modes.Length) ||
            !r.Channels.Select(c => c.MeasurementId).SequenceEqual(r.MeasurementIds))
            throw new FormatException("共同模态算法、参考声明、测点顺序或参数数组无效。");
        CheckText(r.InputFingerprint, "共同模态输入校验");
    }
    private static SharedModalResult? FromDocument(SharedModalDocument? r, Measurement[] items)
    {
        if (r is null) return null;
        var selected = r.MeasurementIds.Select(id => items.SingleOrDefault(m => m.Definition.Id == id)
            ?? throw new FormatException("共同模态引用了不存在的测量项。")).ToArray();
        var input = new SharedModalInput(selected, r.Source, r.MinimumHz, r.MaximumHz, r.InitialFrequencies, r.ReferenceConfirmed, r.SearchSettings);
        if (input.Fingerprint != r.InputFingerprint) throw new FormatException("共同模态结果与测点定义或输入频响的校验不一致。");
        return new(input, r.Modes.Select(m => new SharedMode(m.FrequencyHz, m.DampingRatio)), r.Channels.Select(c => c.Coefficients),
            r.Channels.Select(c => new Complex(c.BackgroundReal, c.BackgroundImaginary)));
    }
}
