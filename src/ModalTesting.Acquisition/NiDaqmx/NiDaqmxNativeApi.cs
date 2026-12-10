using System.Runtime.InteropServices;
using System.Text;
using ModalTesting.Core.Acquisition;

[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace ModalTesting.Acquisition.NiDaqmx;

internal sealed partial class NiDaqmxNativeApi : INiDaqmxApi
{
    private static void RequirePlatform()
    {
        if (!OperatingSystem.IsWindows() || RuntimeInformation.ProcessArchitecture != Architecture.X64)
            throw new PlatformNotSupportedException("NI 采集需要 Windows x64 进程及 NI-DAQmx 驱动。");
    }
    private static void Check(int code, string operation)
    {
        if (code == 0) return;
        var text = new StringBuilder(8192);
        var result = Native.DAQmxGetErrorString(code, text, (uint)text.Capacity);
        // Do not silently accept positive warnings before hardware acceptance establishes their meaning.
        throw new NiDaqmxException(operation, code, result < 0 ? "无法读取驱动错误说明。" : text.ToString());
    }
    private static string Text(Func<StringBuilder?, uint, int> getter, string operation)
    {
        var size = getter(null, 0);
        if (size < 0) Check(size, operation);
        if (size > 1024 * 1024) throw new IOException("NI 返回的文本长度超限。");
        var buffer = new StringBuilder(Math.Max(size, 1));
        Check(getter(buffer, (uint)buffer.Capacity), operation);
        return buffer.ToString();
    }
    public IReadOnlyList<VoltageDevice> GetDevices()
    {
        RequirePlatform();
        var devices = new List<VoltageDevice>();
        foreach (var name in Text(Native.DAQmxGetSysDevNames, "设备列表").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var product = Text((b, n) => Native.DAQmxGetDevProductType(name, b, n), "设备型号");
            Check(Native.DAQmxGetDevIsSimulated(name, out var simulated), "设备来源");
            if (simulated != 0) continue;
            Check(Native.DAQmxGetDevSerialNum(name, out var serial), "设备序列号");
            var channels = Text((b, n) => Native.DAQmxGetDevAIPhysicalChans(name, b, n), "输入通道")
                .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            if (channels.Length == 0) continue;
            var capabilities = NiDeviceCapabilities.Read(product, channels.Length, property => QueryCapability(name, property));
            devices.Add(new VoltageDevice(name, product, serial.ToString("X"), false, channels, capabilities));
        }
        return devices.AsReadOnly();
    }
    public nint CreateTask()
    {
        RequirePlatform();
        var code = Native.DAQmxCreateTask("", out var task);
        if (code != 0 && task != 0) Native.DAQmxClearTask(task);
        Check(code, "创建任务"); return task;
    }
    public void CreateInput(nint task, VoltageInput input) =>
        Check(Native.DAQmxCreateAIVoltageChan(task, input.PhysicalChannel, "", -1, -input.RangeVolts, input.RangeVolts, 10348, null), "电压输入");
    public void ConfigureInput(nint task, VoltageInput input, VoltageDeviceCapabilities capabilities)
    {
        if (capabilities.HasExcitationControl)
        {
            Check(Native.DAQmxSetAIExcitSrc(task, input.PhysicalChannel, input.ExcitationAmps > 0 ? 10200 : 10230), "设置 IEPE 来源");
            Check(Native.DAQmxSetAIExcitVal(task, input.PhysicalChannel, input.ExcitationAmps), "设置 IEPE 电流");
        }
        if (capabilities.Couplings.Count > 1)
            Check(Native.DAQmxSetAICoupling(task, input.PhysicalChannel, input.Coupling == InputCoupling.DC ? 10050 : 10045), "输入耦合");
    }
    public void ConfigureClock(nint task, double rateHz, ulong bufferSamples) =>
        Check(Native.DAQmxCfgSampClkTiming(task, "", rateHz, 10280, 10123, bufferSamples), "同步采样时钟");
    public void Commit(nint task) => Check(Native.DAQmxTaskControl(task, 3), "提交任务配置");
    public double GetActualRate(nint task)
    { Check(Native.DAQmxGetSampClkRate(task, out var value), "实际采样率"); return value; }
    public void VerifyInput(nint task, VoltageInput input, VoltageDeviceCapabilities capabilities)
    {
        Check(Native.DAQmxGetAIMin(task, input.PhysicalChannel, out var minimum), "读取输入下限");
        Check(Native.DAQmxGetAIMax(task, input.PhysicalChannel, out var maximum), "读取输入上限");
        var coupling = capabilities.Couplings[0] == InputCoupling.DC ? 10050 : 10045;
        if (capabilities.Couplings.Count > 1) Check(Native.DAQmxGetAICoupling(task, input.PhysicalChannel, out coupling), "读取耦合");
        var source = 10230; var excitation = 0d;
        if (capabilities.HasExcitationControl)
        {
            Check(Native.DAQmxGetAIExcitSrc(task, input.PhysicalChannel, out source), "读取激励来源");
            Check(Native.DAQmxGetAIExcitVal(task, input.PhysicalChannel, out excitation), "读取激励电流");
        }
        ValidateInputReadback(input, minimum, maximum, coupling, source, excitation);
    }
    internal static void ValidateInputReadback(VoltageInput input, double minimum, double maximum, int coupling, int source, double excitation)
    {
        if (minimum != -input.RangeVolts || maximum != input.RangeVolts || source != (input.ExcitationAmps > 0 ? 10200 : 10230) ||
            !double.IsFinite(excitation) || Math.Abs(excitation - input.ExcitationAmps) > 1e-12 ||
            coupling != (input.Coupling == InputCoupling.DC ? 10050 : 10045))
            throw new IOException("驱动应用的量程、耦合或激励配置与请求不一致，已取消采集。");
    }
    public void DisableExcitation(nint task, IReadOnlyList<VoltageInput> inputs)
    {
        // ClearTask does not remove IEPE on DSA hardware. Commit zero explicitly before clearing.
        var errors = new List<Exception>();
        void Attempt(Action action) { try { action(); } catch (Exception error) { errors.Add(error); } }
        Attempt(() => Check(Native.DAQmxTaskControl(task, 5), "释放资源以关闭 IEPE"));
        foreach (var input in inputs)
        {
            Attempt(() => Check(Native.DAQmxSetAIExcitVal(task, input.PhysicalChannel, 0), "IEPE 电流归零"));
            Attempt(() => Check(Native.DAQmxSetAIExcitSrc(task, input.PhysicalChannel, 10230), "关闭 IEPE 来源"));
        }
        Attempt(() => Commit(task));
        foreach (var input in inputs)
            Attempt(() =>
            {
                // Configuration may have failed before coupling/range was applied. Power-off
                // confirmation depends on excitation only, not on unrelated input settings.
                Check(Native.DAQmxGetAIExcitSrc(task, input.PhysicalChannel, out var source), "核对 IEPE 关闭来源");
                Check(Native.DAQmxGetAIExcitVal(task, input.PhysicalChannel, out var current), "核对 IEPE 关闭电流");
                ValidateExcitationOff(source, current);
            });
        if (errors.Count > 0) throw new AggregateException("未能完成所有通道的 IEPE 关闭与核对。", errors);
    }
    internal static void ValidateExcitationOff(int source, double current)
    {
        if (source != 10230 || !double.IsFinite(current) || current != 0)
            throw new IOException("驱动未确认 IEPE 来源关闭且电流为零。");
    }
    public void Start(nint task) => Check(Native.DAQmxStartTask(task), "开始采集");
    public uint Available(nint task)
    { Check(Native.DAQmxGetReadAvailSampPerChan(task, out var value), "查询可读点数"); return value; }
    public int Read(nint task, int samplesPerChannel, double[] interleaved)
    {
        // bool32 is uint, not the one-byte C# bool. Scans follow native task creation order;
        // the provider restores the caller's logical channel order before publishing samples.
        Check(Native.DAQmxReadAnalogF64(task, samplesPerChannel, .25, 1, interleaved, (uint)interleaved.Length, out var read, 0), "读取电压");
        return read;
    }
    public void Stop(nint task) => Check(Native.DAQmxStopTask(task), "停止采集");
    public void Clear(nint task) => Check(Native.DAQmxClearTask(task), "释放采集任务");

    public IepeDiagnosticSnapshot ReadIepeDiagnostics(nint task, IReadOnlyList<VoltageInput> inputs, long throughSample) =>
        NiIepeFaultReader.Read(inputs, throughSample, fault =>
        {
            uint value;
            var code = fault == NiIepeFault.OpenCurrentLoop
                ? Native.DAQmxGetReadOpenCurrentLoopChansExist(task, out value)
                : Native.DAQmxGetReadOvercurrentChansExist(task, out value);
            Check(code, fault == NiIepeFault.OpenCurrentLoop ? "读取 IEPE 开路状态" : "读取 IEPE 短路状态");
            return value != 0;
        }, fault => Text((b, n) => fault == NiIepeFault.OpenCurrentLoop
            ? Native.DAQmxGetReadOpenCurrentLoopChans(task, b, n) : Native.DAQmxGetReadOvercurrentChans(task, b, n), "读取 IEPE 故障通道"),
        name => Text((b, n) => Native.DAQmxGetPhysicalChanName(task, name, b, n), "定位 IEPE 故障物理通道"));

    private static partial class Native
    {
        private const string Dll = "nicaiu.dll";
        [DllImport(Dll, ExactSpelling = true, CallingConvention = CallingConvention.StdCall)]
        internal static extern int DAQmxGetReadOpenCurrentLoopChansExist(nint task, out uint value);
        [DllImport(Dll, ExactSpelling = true, CallingConvention = CallingConvention.StdCall)]
        internal static extern int DAQmxGetReadOvercurrentChansExist(nint task, out uint value);
        [DllImport(Dll, ExactSpelling = true, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Ansi)]
        internal static extern int DAQmxGetReadOpenCurrentLoopChans(nint task, StringBuilder? value, uint size);
        [DllImport(Dll, ExactSpelling = true, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Ansi)]
        internal static extern int DAQmxGetReadOvercurrentChans(nint task, StringBuilder? value, uint size);
        [DllImport(Dll, ExactSpelling = true, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Ansi)]
        internal static extern int DAQmxGetPhysicalChanName(nint task, string channel, StringBuilder? value, uint size);
        [DllImport(Dll, ExactSpelling = true, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Ansi)]
        internal static extern int DAQmxGetSysDevNames(StringBuilder? value, uint size);
        [DllImport(Dll, ExactSpelling = true, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Ansi)]
        internal static extern int DAQmxGetDevProductType(string device, StringBuilder? value, uint size);
        [DllImport(Dll, ExactSpelling = true, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Ansi)]
        internal static extern int DAQmxGetDevAIPhysicalChans(string device, StringBuilder? value, uint size);
        [DllImport(Dll, ExactSpelling = true, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Ansi)]
        internal static extern int DAQmxGetDevIsSimulated(string device, out uint value);
        [DllImport(Dll, ExactSpelling = true, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Ansi)]
        internal static extern int DAQmxGetDevSerialNum(string device, out uint value);
        [DllImport(Dll, ExactSpelling = true, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Ansi)]
        internal static extern int DAQmxGetErrorString(int code, StringBuilder value, uint size);
        [DllImport(Dll, ExactSpelling = true, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Ansi)]
        internal static extern int DAQmxCreateTask(string name, out nint task);
        [DllImport(Dll, ExactSpelling = true, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Ansi)]
        internal static extern int DAQmxCreateAIVoltageChan(nint task, string physical, string name, int terminal, double minimum, double maximum, int units, string? scale);
        [DllImport(Dll, ExactSpelling = true, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Ansi)]
        internal static extern int DAQmxSetAIExcitSrc(nint task, string channel, int value);
        [DllImport(Dll, ExactSpelling = true, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Ansi)]
        internal static extern int DAQmxSetAIExcitVal(nint task, string channel, double value);
        [DllImport(Dll, ExactSpelling = true, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Ansi)]
        internal static extern int DAQmxSetAICoupling(nint task, string channel, int value);
        [DllImport(Dll, ExactSpelling = true, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Ansi)]
        internal static extern int DAQmxCfgSampClkTiming(nint task, string source, double rate, int edge, int mode, ulong samples);
        [DllImport(Dll, ExactSpelling = true, CallingConvention = CallingConvention.StdCall)]
        internal static extern int DAQmxTaskControl(nint task, int action);
        [DllImport(Dll, ExactSpelling = true, CallingConvention = CallingConvention.StdCall)]
        internal static extern int DAQmxGetSampClkRate(nint task, out double value);
        [DllImport(Dll, ExactSpelling = true, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Ansi)]
        internal static extern int DAQmxGetAIMin(nint task, string channel, out double value);
        [DllImport(Dll, ExactSpelling = true, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Ansi)]
        internal static extern int DAQmxGetAIMax(nint task, string channel, out double value);
        [DllImport(Dll, ExactSpelling = true, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Ansi)]
        internal static extern int DAQmxGetAICoupling(nint task, string channel, out int value);
        [DllImport(Dll, ExactSpelling = true, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Ansi)]
        internal static extern int DAQmxGetAIExcitSrc(nint task, string channel, out int value);
        [DllImport(Dll, ExactSpelling = true, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Ansi)]
        internal static extern int DAQmxGetAIExcitVal(nint task, string channel, out double value);
        [DllImport(Dll, ExactSpelling = true, CallingConvention = CallingConvention.StdCall)]
        internal static extern int DAQmxStartTask(nint task);
        [DllImport(Dll, ExactSpelling = true, CallingConvention = CallingConvention.StdCall)]
        internal static extern int DAQmxGetReadAvailSampPerChan(nint task, out uint value);
        [DllImport(Dll, ExactSpelling = true, CallingConvention = CallingConvention.StdCall)]
        internal static extern int DAQmxReadAnalogF64(nint task, int count, double timeout, uint fillMode, [Out] double[] values, uint size, out int read, nint reserved);
        [DllImport(Dll, ExactSpelling = true, CallingConvention = CallingConvention.StdCall)]
        internal static extern int DAQmxStopTask(nint task);
        [DllImport(Dll, ExactSpelling = true, CallingConvention = CallingConvention.StdCall)]
        internal static extern int DAQmxClearTask(nint task);
    }
}
