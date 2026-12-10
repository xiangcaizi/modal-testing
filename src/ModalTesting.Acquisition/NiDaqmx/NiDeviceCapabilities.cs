using ModalTesting.Core.Acquisition;

namespace ModalTesting.Acquisition.NiDaqmx;

internal enum NiCapability { MeasurementTypes, SampleModes, VoltageRanges, Couplings, MinimumRate, MaximumSingleRate, MaximumMultiRate, Simultaneous, ExcitationCurrents }

/// <summary>Device-property queries only: discovering capabilities never creates or powers a task.</summary>
internal static class NiDeviceCapabilities
{
    internal static VoltageDeviceCapabilities Read(string product, int channelCount, Func<NiCapability, double[]> query)
    {
        try
        {
            double Scalar(NiCapability property)
            {
                var values = query(property);
                if (values.Length != 1 || !double.IsFinite(values[0])) throw new IOException($"{property} 返回无效值。");
                return values[0];
            }
            var measurements = query(NiCapability.MeasurementTypes);
            if (!measurements.Contains(10322)) return Unavailable("设备未报告电压输入能力；当前软件使用原始电压采集。");
            if (!query(NiCapability.SampleModes).Contains(10123)) return Unavailable("设备不支持当前流程需要的连续采样。");
            if (Scalar(NiCapability.Simultaneous) != 1) return Unavailable("当前同步采集接口尚未支持此设备的非同步输入。");
            var ranges = query(NiCapability.VoltageRanges);
            if (ranges.Length == 0 || ranges.Length % 2 != 0 || ranges.Any(v => !double.IsFinite(v))) throw new IOException("电压量程查询返回无效范围。");
            var symmetric = Enumerable.Range(0, ranges.Length / 2).Where(i => ranges[2 * i] < 0 && ranges[2 * i + 1] == -ranges[2 * i])
                .Select(i => ranges[2 * i + 1]).ToArray();
            if (symmetric.Length == 0) return Unavailable("当前采集接口尚未支持此设备的非对称电压量程。");
            var mask = Scalar(NiCapability.Couplings);
            if (mask != Math.Truncate(mask) || mask < 0 || mask > int.MaxValue) throw new IOException("耦合能力查询返回无效值。");
            var couplings = new List<InputCoupling>();
            if (((int)mask & 2) != 0) couplings.Add(InputCoupling.DC);
            if (((int)mask & 1) != 0) couplings.Add(InputCoupling.AC);
            if (couplings.Count == 0) return Unavailable("设备未报告可用的 AC/DC 耦合方式。");
            var reportedMinimum = Scalar(NiCapability.MinimumRate);
            if (reportedMinimum < 0) throw new IOException("最低采样率查询返回无效值。");
            var minimum = Math.Max(1000, reportedMinimum);
            var maximum = Math.Min(102400, Math.Min(Scalar(NiCapability.MaximumSingleRate), Scalar(NiCapability.MaximumMultiRate)));
            if (minimum <= 0 || maximum < minimum || channelCount is < 1 or > 64) throw new IOException("设备采样率或通道数不在当前采集接口支持范围内。");
            var currents = Array.Empty<double>();
            var iepeNote = "设备未报告 ICP/IEPE 加速度输入能力，内部 IEPE 不可用。";
            if (measurements.Contains(10356) && couplings.Contains(InputCoupling.AC))
            {
                try
                {
                    var values = query(NiCapability.ExcitationCurrents);
                    if (values.Any(a => !double.IsFinite(a) || a < 0)) throw new IOException("返回无效电流值。");
                    currents = values.Where(a => a > 0 && a <= .02).Distinct().Order().ToArray();
                    iepeNote = currents.Length == 0 ? "驱动未报告本软件可用的内部 IEPE 电流。" : "IEPE 电流选项来自驱动；选择后在开始采集时供电。";
                }
                catch (Exception error) when (QueryError(error)) { return Unavailable("IEPE 能力查询失败，暂不可采集：" + error.Message + " 请刷新设备后重试。"); }
            }
            // Fault status APIs are not device capability properties. Keep only documented,
            // tested diagnostic paths; their absence must never be reported as a healthy line.
            var diagnostics = product == "USB-4431";
            var diagnosticNote = diagnostics ? "支持 IEPE 开路/短路检查。" : product is "NI 9234" or "9234"
                ? "NI 9234 不提供本软件使用的 IEPE 开路/短路检测接口；可供电采集，线路状态需人工检查。"
                : "此设备的 IEPE 线路检测尚未适配；可按已查询的供电能力采集，线路状态需人工检查。";
            var range = symmetric.Max();
            return new(true, channelCount, minimum, maximum, null,
                $"{product} · 驱动能力已读取：{channelCount} 路同步输入，使用 ±{range:G6} V，{minimum:G7}—{maximum:G7} Hz。实际采样率以任务读回为准；本型号实机验收需另行确认。",
                currents.FirstOrDefault(), range)
            {
                SupportedIepeCurrents = Array.AsReadOnly(currents), SupportedCouplings = couplings.AsReadOnly(),
                SupportsIepeDiagnostics = diagnostics, SettleAfterStart = product != "USB-4431",
                ExcitationControlSupported = measurements.Contains(10356),
                IepeAvailability = iepeNote, DiagnosticAvailability = diagnosticNote
            };
        }
        catch (Exception error) when (QueryError(error)) { return Unavailable("设备能力查询失败：" + error.Message + " 请刷新设备后重试。"); }
    }
    private static bool QueryError(Exception error) => error is IOException or NotSupportedException or EntryPointNotFoundException or ArgumentException;
    private static VoltageDeviceCapabilities Unavailable(string reason) => VoltageDeviceCapabilities.Unsupported with
    { Description = reason, IepeAvailability = reason, SupportsIepeDiagnostics = false, DiagnosticAvailability = reason };
}
