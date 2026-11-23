using ModalTesting.Core.Acquisition;

namespace ModalTesting.Acquisition.NiDaqmx;

internal enum NiIepeFault { OpenCurrentLoop, Overcurrent }

/// <summary>Read Exists once before its cached channel list. These queries clear hardware fault latches.</summary>
internal static class NiIepeFaultReader
{
    internal static IepeDiagnosticSnapshot Read(IReadOnlyList<VoltageInput> inputs, long throughSample,
        Func<NiIepeFault, bool> exists, Func<NiIepeFault, string> channels, Func<string, string> physicalChannel)
    {
        if (!inputs.Any(i => i.ExcitationAmps > 0)) return IepeDiagnosticSnapshot.Pending(inputs);
        var errors = new List<string>();
        HashSet<string>? ReadFault(NiIepeFault fault)
        {
            try
            {
                var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (!exists(fault)) return result;
                var names = channels(fault).Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
                if (names.Length == 0) throw new IOException("驱动报告故障但未返回通道，无法定位。");
                foreach (var name in names)
                {
                    var physical = physicalChannel(name).Trim();
                    if (!inputs.Any(i => i.ExcitationAmps > 0 && string.Equals(i.PhysicalChannel, physical, StringComparison.OrdinalIgnoreCase)))
                        throw new IOException($"驱动故障通道 {name} 无法对应本次启用 IEPE 的输入。");
                    result.Add(physical);
                }
                return result;
            }
            catch (Exception e) when (e is IOException or NotSupportedException or EntryPointNotFoundException or DllNotFoundException)
            {
                errors.Add((fault == NiIepeFault.OpenCurrentLoop ? "开路检测：" : "短路检测：") + e.Message);
                return null;
            }
        }
        var open = ReadFault(NiIepeFault.OpenCurrentLoop);
        var shorted = ReadFault(NiIepeFault.Overcurrent);
        return new(inputs.Select(i =>
        {
            if (i.ExcitationAmps == 0) return new IepeChannelDiagnostic(i.PhysicalChannel, IepeLineState.Disabled);
            var o = open?.Contains(i.PhysicalChannel) == true; var s = shorted?.Contains(i.PhysicalChannel) == true;
            var state = o && s ? IepeLineState.OpenAndShort : o ? IepeLineState.OpenCircuit : s ? IepeLineState.ShortCircuit
                : open is null || shorted is null ? IepeLineState.Unavailable : IepeLineState.NoFaultDetected;
            return new IepeChannelDiagnostic(i.PhysicalChannel, state, string.Join("；", errors));
        }), DateTimeOffset.UtcNow, throughSample);
    }
}
