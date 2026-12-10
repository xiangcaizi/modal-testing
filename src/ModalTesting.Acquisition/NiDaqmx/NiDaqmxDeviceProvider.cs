using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using Microsoft.Win32.SafeHandles;
using ModalTesting.Core.Acquisition;

namespace ModalTesting.Acquisition.NiDaqmx;

/// <summary>Capability-queried NI synchronous voltage adapter; explicit per-input IEPE, no AO/reset/self-test.</summary>
public sealed class NiDaqmxDeviceProvider : IVoltageDeviceProvider
{
    private readonly INiDaqmxApi api;
    private readonly TimeSpan noDataTimeout;
    private readonly TimeSpan iepeSettlingTime;
    public NiDaqmxDeviceProvider() : this(new NiDaqmxNativeApi(), TimeSpan.FromSeconds(5)) { }
    internal NiDaqmxDeviceProvider(INiDaqmxApi api, TimeSpan noDataTimeout, TimeSpan? iepeSettlingTime = null)
    {
        if (noDataTimeout <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(noDataTimeout));
        this.api = api; this.noDataTimeout = noDataTimeout;
        this.iepeSettlingTime = iepeSettlingTime ?? TimeSpan.FromSeconds(5);
        if (this.iepeSettlingTime < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(iepeSettlingTime));
    }
    public IReadOnlyList<VoltageDevice> GetDevices() => api.GetDevices();
    public IVoltageStream Open(VoltageCaptureSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        // Re-enumerate at acquisition time: a previous UI selection is not proof of a connected device.
        var device = GetDevices().SingleOrDefault(d => d.Name == settings.DeviceName)
            ?? throw new IOException("未找到所选设备，请连接设备后刷新。");
        _ = new VoltageStreamInfo(device, settings, settings.RequestedRateHz);
        // DSA devices require ascending physical AI numbers, independently of UI/sensor order.
        var nativeInputs = settings.Inputs.Select((input, index) => (Input: input, LogicalIndex: index))
            .OrderBy(item => int.Parse(item.Input.PhysicalChannel.AsSpan(settings.DeviceName.Length + 3), CultureInfo.InvariantCulture)).ToArray();
        var task = new OwnedTask(api, api.CreateTask());
        try
        {
            // Create every channel before setting excitation. A failed creation must not attempt
            // to disable/commit channels that never existed in the task.
            foreach (var item in nativeInputs) api.CreateInput(task.Value, item.Input);
            foreach (var item in nativeInputs)
            {
                var input = item.Input;
                if (input.ExcitationAmps > 0) task.ExcitedInputs.Add(input);
                api.ConfigureInput(task.Value, input, device.Capabilities);
            }
            api.ConfigureClock(task.Value, settings.RequestedRateHz, (ulong)Math.Ceiling(settings.RequestedRateHz * 2));
            api.Commit(task.Value);
            foreach (var input in settings.Inputs) api.VerifyInput(task.Value, input, device.Capabilities);
            var info = new VoltageStreamInfo(device, settings, api.GetActualRate(task.Value));
            return new Stream(api, task, info, noDataTimeout, nativeInputs.Select(item => item.LogicalIndex).ToArray(), iepeSettlingTime);
        }
        catch (Exception original)
        {
            try { task.ClearChecked(); }
            catch (Exception cleanup) { throw new AggregateException("配置失败，且释放 NI 任务失败。", original, cleanup); }
            throw;
        }
    }

    private sealed class OwnedTask : SafeHandleZeroOrMinusOneIsInvalid
    {
        // The SafeHandle finalizer is a last resort; normal paths clear synchronously and report errors.
        private readonly INiDaqmxApi api;
        public List<VoltageInput> ExcitedInputs { get; } = [];
        public OwnedTask(INiDaqmxApi api, nint value) : base(true)
        {
            this.api = api;
            if (value == 0 || value == -1) throw new IOException("NI-DAQmx 返回了无效任务句柄。");
            SetHandle(value);
        }
        public nint Value
        {
            get { ObjectDisposedException.ThrowIf(IsClosed, this); return handle; }
        }
        public void ClearChecked()
        {
            if (IsClosed) return;
            var current = Value;
            SetHandleAsInvalid();
            var errors = new List<Exception>();
            if (ExcitedInputs.Count > 0)
                try { api.DisableExcitation(current, ExcitedInputs); }
                catch (Exception error) { errors.Add(new IOException("未能确认 IEPE 已关闭；请停止使用，断开采集设备供电后再换线。", error)); }
            try { api.Clear(current); } catch (Exception error) { errors.Add(error); }
            if (errors.Count > 0) throw new AggregateException("关闭 NI 任务失败。", errors);
        }
        protected override bool ReleaseHandle()
        {
            var success = true;
            if (ExcitedInputs.Count > 0) try { api.Stop(handle); } catch { success = false; }
            if (ExcitedInputs.Count > 0) try { api.DisableExcitation(handle, ExcitedInputs); } catch { success = false; }
            try { api.Clear(handle); } catch { success = false; }
            return success;
        }
    }

    private sealed class Stream(INiDaqmxApi api, OwnedTask task, VoltageStreamInfo info, TimeSpan noDataTimeout, int[] nativeToLogical, TimeSpan iepeSettlingTime) : IVoltageStream
    {
        private readonly bool reorderSamples = nativeToLogical.Where((logical, native) => logical != native).Any();
        private int readerStarted, disposed;
        private bool startAttempted;
        private Exception? readFailure;
        public VoltageStreamInfo Info { get; } = info;
        private IepeDiagnosticSnapshot diagnostics = info.Device.Capabilities.SupportsIepeDiagnostics
            ? IepeDiagnosticSnapshot.Pending(info.Settings.Inputs)
            : IepeDiagnosticSnapshot.Unsupported(info.Settings.Inputs, info.Device.Capabilities.DiagnosticAvailability);
        public IepeDiagnosticSnapshot IepeDiagnostics => Volatile.Read(ref diagnostics);

        public async IAsyncEnumerable<RawVoltageBlock> ReadAsync([EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref disposed) != 0, this);
            if (Interlocked.Exchange(ref readerStarted, 1) != 0) throw new InvalidOperationException("每个 NI 任务只允许读取一次。");
            long next = 0;
            try
            {
                try
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    // Wait after committing IEPE, before starting the sample clock; no samples are discarded.
                    if (Info.Settings.Inputs.Any(i => i.ExcitationAmps > 0) && !Info.Device.Capabilities.SettleAfterStart)
                        await Task.Delay(iepeSettlingTime, cancellationToken).ConfigureAwait(false);
                    cancellationToken.ThrowIfCancellationRequested(); startAttempted = true; api.Start(task.Value);
                    if (Info.Settings.Inputs.Any(i => i.ExcitationAmps > 0) && Info.Device.Capabilities.SettleAfterStart)
                    {
                        // C Series excitation can begin at Start. Drain the settling samples so
                        // neither the hardware buffer nor saved data includes the power-on transient.
                        var remaining = checked((long)Math.Ceiling(Info.ActualRateHz * iepeSettlingTime.TotalSeconds));
                        while (remaining > 0)
                        {
                            var discarded = await ReadNextAsync(0, cancellationToken, (int)Math.Min(4096, remaining)).ConfigureAwait(false);
                            remaining -= discarded.SampleCount;
                        }
                    }
                }
                catch (Exception error) { readFailure = error; throw; }
                while (true)
                {
                    var block = await ReadNextAsync(next, cancellationToken).ConfigureAwait(false);
                    next = checked(next + block.SampleCount);
                    yield return block;
                }
            }
            finally { Dispose(); }
        }

        private async Task<RawVoltageBlock> ReadNextAsync(long next, CancellationToken token, int maximumSamples = 4096)
        {
            try
            {
                var wait = Stopwatch.StartNew();
                uint available;
                while (true)
                {
                    token.ThrowIfCancellationRequested();
                    available = api.Available(task.Value);
                    if (available > 0) break;
                    if (wait.Elapsed >= noDataTimeout) throw new TimeoutException("NI 采集持续未返回数据；已停止本次采集。");
                    await Task.Delay(10, token).ConfigureAwait(false);
                }
                var count = (int)Math.Min(available, (uint)maximumSamples);
                var buffer = new double[count * Info.Settings.Inputs.Count];
                var read = api.Read(task.Value, count, buffer);
                token.ThrowIfCancellationRequested();
                if (read != count) throw new InvalidDataException("NI 返回的点数与请求不符；未继续拼接可能不完整的数据。");
                if (Info.Settings.Inputs.Any(i => i.ExcitationAmps > 0) && Info.Device.Capabilities.SupportsIepeDiagnostics)
                {
                    var snapshot = api.ReadIepeDiagnostics(task.Value, Info.Settings.Inputs, checked(next + read));
                    Volatile.Write(ref diagnostics, snapshot);
                    if (snapshot.RequiresStop)
                        throw new IOException("IEPE 线路检测：" + snapshot.ProblemDescription +
                            "。已停止采集，本次读取块未保存；此前已写入的数据保留，仍需复核。请停止供电后检查传感器和接头。未检出故障也不代表灵敏度或安装正常。");
                }
                if (reorderSamples)
                {
                    var logicalBuffer = new double[buffer.Length];
                    for (var scan = 0; scan < buffer.Length; scan += nativeToLogical.Length)
                        for (var channel = 0; channel < nativeToLogical.Length; channel++)
                            logicalBuffer[scan + nativeToLogical[channel]] = buffer[scan + channel];
                    buffer = logicalBuffer;
                }
                return new RawVoltageBlock(next, Info.Settings.Inputs.Count, buffer);
            }
            catch (Exception error) { readFailure = error; throw; }
        }

        // Dispose after the reader has completed/cancelled; never race Stop/Clear with a native read.
        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) != 0) return;
            var errors = new List<Exception>();
            if (startAttempted) { try { api.Stop(task.Value); } catch (Exception error) { errors.Add(error); } }
            try { task.ClearChecked(); } catch (Exception error) { errors.Add(error); }
            if (errors.Count == 0) return;
            if (readFailure is not null) errors.Insert(0, readFailure);
            throw new AggregateException("NI 任务结束时出现错误，请检查设备连接后重试。", errors);
        }
    }
}
