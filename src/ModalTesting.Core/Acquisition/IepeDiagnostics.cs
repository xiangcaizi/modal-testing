namespace ModalTesting.Core.Acquisition;

public enum IepeLineState { Disabled, Pending, NoFaultDetected, OpenCircuit, ShortCircuit, OpenAndShort, Unavailable, NotSupported }

public sealed record IepeChannelDiagnostic(string PhysicalChannel, IepeLineState State, string Detail = "")
{
    public string Description => State switch
    {
        IepeLineState.Disabled => "IEPE 未启用 · 不检测",
        IepeLineState.Pending => "待检测 · 供电配置不等于线路正常",
        IepeLineState.NoFaultDetected => "未检出开路/短路",
        IepeLineState.OpenCircuit => "检测到开路",
        IepeLineState.ShortCircuit => "检测到短路",
        IepeLineState.OpenAndShort => "检测区间内报告开路及短路",
        IepeLineState.NotSupported => "线路检测不可用 · 不代表线路正常",
        _ => "状态无法读取"
    };
    public bool RequiresStop => State is IepeLineState.OpenCircuit or IepeLineState.ShortCircuit or IepeLineState.OpenAndShort or IepeLineState.Unavailable || State != IepeLineState.NotSupported && Detail.Length > 0;
}

/// <summary>Immutable hardware observation, not a calibration or a guarantee of valid vibration data.</summary>
public sealed class IepeDiagnosticSnapshot
{
    public IepeDiagnosticSnapshot(IEnumerable<IepeChannelDiagnostic> channels, DateTimeOffset? checkedUtc = null, long? throughSample = null)
    {
        var copy = channels.ToArray();
        if (copy.Length is < 1 or > 64 || copy.Any(c => string.IsNullOrWhiteSpace(c.PhysicalChannel) || !Enum.IsDefined(c.State) || c.Detail is null) ||
            copy.Select(c => c.PhysicalChannel).Distinct(StringComparer.OrdinalIgnoreCase).Count() != copy.Length || throughSample < 0 || checkedUtc?.Offset != null && checkedUtc.Value.Offset != TimeSpan.Zero)
            throw new ArgumentException("IEPE 检测快照的通道、时间或样本位置无效。");
        Channels = Array.AsReadOnly(copy); CheckedUtc = checkedUtc; ThroughSample = throughSample;
    }
    public IReadOnlyList<IepeChannelDiagnostic> Channels { get; }
    public DateTimeOffset? CheckedUtc { get; }
    /// <summary>Exclusive end of the latest native read; fault onset cannot be located to an exact sample.</summary>
    public long? ThroughSample { get; }
    public bool RequiresStop => Channels.Any(c => c.RequiresStop);
    public string ProblemDescription => string.Join("；", Channels.Where(c => c.RequiresStop)
        .Select(c => $"{c.PhysicalChannel}：{c.Description}" + (c.Detail.Length > 0 ? $"（{c.Detail}）" : "")));
    public static IepeDiagnosticSnapshot Pending(IReadOnlyList<VoltageInput> inputs) => new(inputs.Select(i =>
        new IepeChannelDiagnostic(i.PhysicalChannel, i.ExcitationAmps > 0 ? IepeLineState.Pending : IepeLineState.Disabled)));
    public static IepeDiagnosticSnapshot Unsupported(IReadOnlyList<VoltageInput> inputs, string reason) => new(inputs.Select(i =>
        new IepeChannelDiagnostic(i.PhysicalChannel, i.ExcitationAmps > 0 ? IepeLineState.NotSupported : IepeLineState.Disabled,
            i.ExcitationAmps > 0 ? reason : "")));
}
