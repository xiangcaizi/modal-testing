using System.Globalization;

namespace ModalTesting.Core.Signals;

/// <summary>Editable project settings; no device is started when restoring a draft.</summary>
public sealed record LiveImpactCaptureDraft(bool Enabled = false, string TargetCount = "3", string SegmentLength = "8192",
    string Threshold = "10", string PreTrigger = "512", string TailLimit = "0.05", string PreLimit = "0.05")
{
    public void Validate()
    {
        if (new[] { TargetCount, SegmentLength, Threshold, PreTrigger, TailLimit, PreLimit }
            .Any(s => s is null || s.Length > 128 || s.Any(char.IsControl)))
            throw new ArgumentException("实时敲击设置文本无效。");
    }
    public LiveImpactCaptureSettings Parse()
    {
        Validate(); var c = CultureInfo.InvariantCulture;
        return new(int.Parse(TargetCount, c), int.Parse(SegmentLength, c),
            new(double.Parse(Threshold, c), int.Parse(PreTrigger, c), double.Parse(TailLimit, c), double.Parse(PreLimit, c)));
    }
}

public sealed record LiveImpactCaptureSettings(int TargetCount, int SegmentLength, SignalImpactSettings Quality)
{
    public (int Reference, int[] Responses) Channels(SignalSetup setup)
    {
        var references = setup.Channels.Select((c, i) => (c, i)).Where(x => x.c.Role == SignalChannelRole.Reference).ToArray();
        var responses = setup.Channels.Select((c, i) => (c, i)).Where(x => x.c.Role == SignalChannelRole.Response).ToArray();
        if (references.Length != 1 || references[0].c.Sensor?.Calibration.Kind != SignalSensorKind.Force ||
            responses.Length == 0 || responses.Any(x => x.c.Sensor?.Calibration.Kind != SignalSensorKind.Acceleration))
            throw new ArgumentException("实时敲击需要一个已标定的力参考和至少一个已标定的加速度响应。请在“通道与传感器”设置用途；其余通道可设为普通测量。");
        if (TargetCount is < 2 or > 100 || Quality is null)
            throw new ArgumentException("目标合格次数须为 2—100 次。");
        var options = new SignalAnalysisOptions(references[0].i, 0, SegmentLength, SegmentLength, 0, SignalWindow.Rectangular, true,
            SignalCalibrationSet.From(setup.Channels.Select(c => c.Sensor?.Calibration ?? SignalCalibration.Voltage).ToArray()));
        options.Validate(SegmentLength, setup.Channels.Count); Quality.Validate(options);
        if ((long)responses.Length * (SegmentLength / 2 + 1) > 200_000)
            throw new ArgumentException("响应通道数与分段长度对应的总谱点数不能超过 20 万。");
        return (references[0].i, responses.Select(x => x.i).ToArray());
    }
    public SignalAnalysisOptions Options(SignalHeader header, long samples)
    {
        var setup = header.Configuration?.Setup ?? throw new ArgumentException("实时敲击缺少通道与传感器配置。");
        var (reference, _) = Channels(setup);
        // Resolve the actual recording order through the frozen physical mapping.
        var physical = header.Configuration!.Routes.Single(r => r.ChannelId == setup.Channels[reference].Id).PhysicalChannel;
        reference = header.Channels.ToList().FindIndex(c => c.PhysicalChannel == physical);
        return new(reference, 0, samples, SegmentLength, 0, SignalWindow.Rectangular, true,
            SignalCalibrationSet.From(Enumerable.Range(0, header.Channels.Count).Select(header.RecordedCalibration).ToArray()));
    }
    public int[] Responses(SignalHeader header)
    {
        _ = Channels(header.Configuration?.Setup ?? throw new ArgumentException("实时敲击缺少通道配置。"));
        return Enumerable.Range(0, header.Channels.Count)
            .Where(i => header.Configuration.ForPhysicalChannel(header.Channels[i].PhysicalChannel).Role == SignalChannelRole.Response).ToArray();
    }
}
