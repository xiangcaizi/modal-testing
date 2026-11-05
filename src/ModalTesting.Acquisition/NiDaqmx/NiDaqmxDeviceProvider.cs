using System.Diagnostics;
using System.Runtime.CompilerServices;
using Microsoft.Win32.SafeHandles;
using ModalTesting.Core.Acquisition;

namespace ModalTesting.Acquisition.NiDaqmx;

/// <summary>Physical USB-4431 only. No AO, reset, self-test, or sensor excitation.</summary>
public sealed class NiDaqmxDeviceProvider : IVoltageDeviceProvider
{
    private readonly INiDaqmxApi api;
    private readonly TimeSpan noDataTimeout;
    public NiDaqmxDeviceProvider() : this(new NiDaqmxNativeApi(), TimeSpan.FromSeconds(5)) { }
    internal NiDaqmxDeviceProvider(INiDaqmxApi api, TimeSpan noDataTimeout)
    {
        if (noDataTimeout <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(noDataTimeout));
        this.api = api; this.noDataTimeout = noDataTimeout;
    }
    public IReadOnlyList<VoltageDevice> GetDevices() => api.GetDevices();
    public IVoltageStream Open(VoltageCaptureSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        // Re-enumerate at acquisition time: a previous UI selection is not proof of a connected device.
        var device = GetDevices().SingleOrDefault(d => d.Name == settings.DeviceName)
            ?? throw new IOException("未找到所选 USB-4431，请连接设备后刷新。");
        _ = new VoltageStreamInfo(device, settings, settings.RequestedRateHz);
        var task = new OwnedTask(api, api.CreateTask());
        try
        {
            api.ConfigureInput(task.Value, settings.Channel1);
            api.ConfigureInput(task.Value, settings.Channel2);
            api.ConfigureClock(task.Value, settings.RequestedRateHz, (ulong)Math.Ceiling(settings.RequestedRateHz * 2));
            api.Commit(task.Value);
            api.VerifyInput(task.Value, settings.Channel1);
            api.VerifyInput(task.Value, settings.Channel2);
            var info = new VoltageStreamInfo(device, settings, api.GetActualRate(task.Value));
            return new Stream(api, task, info, noDataTimeout);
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
            api.Clear(current);
        }
        protected override bool ReleaseHandle()
        {
            try { api.Clear(handle); return true; } catch { return false; }
        }
    }

    private sealed class Stream(INiDaqmxApi api, OwnedTask task, VoltageStreamInfo info, TimeSpan noDataTimeout) : IVoltageStream
    {
        private int readerStarted, disposed;
        private bool startAttempted;
        private Exception? readFailure;
        public VoltageStreamInfo Info { get; } = info;

        public async IAsyncEnumerable<RawVoltageBlock> ReadAsync([EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref disposed) != 0, this);
            if (Interlocked.Exchange(ref readerStarted, 1) != 0) throw new InvalidOperationException("每个 NI 任务只允许读取一次。");
            long next = 0;
            try
            {
                try { cancellationToken.ThrowIfCancellationRequested(); startAttempted = true; api.Start(task.Value); }
                catch (Exception error) { readFailure = error; throw; }
                while (true)
                {
                    var block = await ReadNextAsync(next, cancellationToken).ConfigureAwait(false);
                    next = checked(next + block.Samples.Count);
                    yield return block;
                }
            }
            finally { Dispose(); }
        }

        private async Task<RawVoltageBlock> ReadNextAsync(long next, CancellationToken token)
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
                var count = (int)Math.Min(available, 4096u);
                var buffer = new double[count * 2];
                var read = api.Read(task.Value, count, buffer);
                token.ThrowIfCancellationRequested();
                if (read != count) throw new InvalidDataException("NI 返回的点数与请求不符；未继续拼接可能不完整的数据。");
                return new RawVoltageBlock(next, Enumerable.Range(0, read).Select(i => new RawVoltageSample(buffer[2 * i], buffer[2 * i + 1])));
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
