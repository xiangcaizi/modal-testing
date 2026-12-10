using System.Runtime.InteropServices;

namespace ModalTesting.Acquisition.NiDaqmx;

internal sealed partial class NiDaqmxNativeApi
{
    private delegate int NumberQuery(out double value);
    private static double[] Number(NumberQuery getter, string operation)
    { Check(getter(out var value), operation); return [value]; }
    private static double[] Doubles(Func<double[]?, uint, int> getter, string operation)
    {
        var size = getter(null, 0);
        if (size < 0) Check(size, operation);
        if (size > 4096) throw new IOException(operation + "返回的数组超限。");
        if (size == 0) return [];
        var values = new double[size]; Check(getter(values, (uint)size), operation); return values;
    }
    private static double[] Integers(Func<int[]?, uint, int> getter, string operation)
    {
        var size = getter(null, 0);
        if (size < 0) Check(size, operation);
        if (size > 4096) throw new IOException(operation + "返回的数组超限。");
        if (size == 0) return [];
        var values = new int[size]; Check(getter(values, (uint)size), operation); return values.Select(v => (double)v).ToArray();
    }
    private static double[] QueryCapability(string device, NiCapability property)
    {
        if (property == NiCapability.Couplings)
        { Check(Native.DAQmxGetDevAICouplings(device, out var mask), "查询耦合能力"); return [mask]; }
        if (property == NiCapability.Simultaneous)
        { Check(Native.DAQmxGetDevAISimultaneousSamplingSupported(device, out var value), "查询同步采样能力"); return [value]; }
        return property switch
        {
            NiCapability.MeasurementTypes => Integers((a, n) => Native.DAQmxGetDevAISupportedMeasTypes(device, a, n), "查询输入类型"),
            NiCapability.SampleModes => Integers((a, n) => Native.DAQmxGetDevAISampModes(device, a, n), "查询采样模式"),
            NiCapability.VoltageRanges => Doubles((a, n) => Native.DAQmxGetDevAIVoltageRngs(device, a, n), "查询电压量程"),
            NiCapability.ExcitationCurrents => Doubles((a, n) => Native.DAQmxGetDevAICurrentIntExcitDiscreteVals(device, a, n), "查询 IEPE 电流"),
            NiCapability.MinimumRate => Number((out double v) => Native.DAQmxGetDevAIMinRate(device, out v), "查询最低采样率"),
            NiCapability.MaximumSingleRate => Number((out double v) => Native.DAQmxGetDevAIMaxSingleChanRate(device, out v), "查询单通道最高采样率"),
            NiCapability.MaximumMultiRate => Number((out double v) => Native.DAQmxGetDevAIMaxMultiChanRate(device, out v), "查询多通道最高采样率"),
            _ => throw new ArgumentOutOfRangeException(nameof(property))
        };
    }
    private static partial class Native
    {
        [DllImport(Dll, ExactSpelling = true, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Ansi)]
        internal static extern int DAQmxGetDevAISupportedMeasTypes(string device, [Out] int[]? values, uint size);
        [DllImport(Dll, ExactSpelling = true, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Ansi)]
        internal static extern int DAQmxGetDevAISampModes(string device, [Out] int[]? values, uint size);
        [DllImport(Dll, ExactSpelling = true, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Ansi)]
        internal static extern int DAQmxGetDevAIVoltageRngs(string device, [Out] double[]? values, uint size);
        [DllImport(Dll, ExactSpelling = true, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Ansi)]
        internal static extern int DAQmxGetDevAICurrentIntExcitDiscreteVals(string device, [Out] double[]? values, uint size);
        [DllImport(Dll, ExactSpelling = true, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Ansi)]
        internal static extern int DAQmxGetDevAICouplings(string device, out int value);
        [DllImport(Dll, ExactSpelling = true, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Ansi)]
        internal static extern int DAQmxGetDevAISimultaneousSamplingSupported(string device, out uint value);
        [DllImport(Dll, ExactSpelling = true, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Ansi)]
        internal static extern int DAQmxGetDevAIMinRate(string device, out double value);
        [DllImport(Dll, ExactSpelling = true, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Ansi)]
        internal static extern int DAQmxGetDevAIMaxSingleChanRate(string device, out double value);
        [DllImport(Dll, ExactSpelling = true, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Ansi)]
        internal static extern int DAQmxGetDevAIMaxMultiChanRate(string device, out double value);
    }
}
