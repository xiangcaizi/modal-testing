using ModalTesting.Core.Signals;

namespace ModalTesting.Core.Models;

public sealed record RefinementInputChannel(Guid Id, string Name, IReadOnlyList<FrfSample> Samples);

/// <summary>Validated numerical input shared by SISO and SIMO refinement; never duplicates a response.</summary>
public sealed class ModalRefinementInput
{
    public ModalRefinementInput(AdvancedSharedModalInput input)
    {
        Options = input.Options;
        Channels = Array.AsReadOnly(input.Channels.Select(c => new RefinementInputChannel(c.Definition.Id, c.Definition.Name, c.Samples)).ToArray());
        Transfers = input.Transfers;
    }
    public ModalRefinementInput(AdvancedModalResult baseline, SignalTransferInput? transfer)
    {
        if (transfer is not null && (baseline.Input.Source != transfer.Response.Source || !baseline.Input.Samples.SequenceEqual(transfer.Response.Samples)))
            throw new ArgumentException("单响应精修的 H1 来源与扫描输入不一致。");
        Options = baseline.Options;
        // Empty ID denotes the sole numerical response, not a fabricated measurement or physical channel.
        Channels = Array.AsReadOnly(new[] { new RefinementInputChannel(Guid.Empty, "当前响应", baseline.Band) });
        Transfers = Array.AsReadOnly(new[] { transfer });
    }
    public bool IsSingleResponse => Channels.Count == 1;
    public ModalScanOptions Options { get; }
    public IReadOnlyList<RefinementInputChannel> Channels { get; }
    public IReadOnlyList<SignalTransferInput?> Transfers { get; }
}
