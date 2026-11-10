using System.Globalization;
using System.IO;
using ModalTesting.Acquisition;
using ModalTesting.Core.Acquisition;
using OxyPlot;
using OxyPlot.Axes;
using OxyPlot.Legends;
using OxyPlot.Series;

namespace ModalTesting.Desktop.ViewModels;

public sealed partial class MainWindowViewModel
{
    private readonly IVoltageDeviceProvider voltageProvider;
    private CancellationTokenSource? voltageCancellation;
    private IReadOnlyList<VoltageDevice> voltageDevices = Array.Empty<VoltageDevice>();
    private VoltageDevice? selectedVoltageDevice;
    private string voltageChannel1 = "", voltageChannel2 = "", voltageRate = "4096", voltageCount = "8192";
    private InputCoupling voltageCoupling = InputCoupling.DC;
    private string voltageDeviceStatus = "尚未检查设备；连接采集卡后点击“刷新设备”。";
    public IReadOnlyList<VoltageDevice> VoltageDevices => voltageDevices;
    public IReadOnlyList<InputCoupling> VoltageCouplings { get; } = Array.AsReadOnly(new[] { InputCoupling.DC, InputCoupling.AC });
    public IReadOnlyList<string> VoltageChannels => selectedVoltageDevice?.InputChannels ?? Array.Empty<string>();
    public VoltageDevice? SelectedVoltageDevice
    {
        get => selectedVoltageDevice;
        set
        {
            if (IsBusy || (value is not null && !VoltageDevices.Contains(value)) || !Set(ref selectedVoltageDevice, value)) return;
            Changed(nameof(VoltageChannels));
            VoltageChannel1 = value?.InputChannels.ElementAtOrDefault(0) ?? ""; VoltageChannel2 = value?.InputChannels.ElementAtOrDefault(1) ?? "";
            Changed(nameof(SignalDeviceCapabilities));
            RefreshVoltageCommands();
        }
    }
    public string VoltageChannel1 { get => voltageChannel1; set => Set(ref voltageChannel1, value); }
    public string VoltageChannel2 { get => voltageChannel2; set => Set(ref voltageChannel2, value); }
    public string VoltageRate { get => voltageRate; set => Set(ref voltageRate, value); }
    public string VoltageCount { get => voltageCount; set => Set(ref voltageCount, value); }
    public InputCoupling VoltageCoupling { get => voltageCoupling; set { if (Set(ref voltageCoupling, value)) Changed(nameof(SignalSetupSummary)); } }
    public string VoltageDeviceStatus { get => voltageDeviceStatus; private set => Set(ref voltageDeviceStatus, value); }
    public bool IsVoltageCapturing { get; private set; }
    public VoltageRecord? VoltageRecord { get; private set; }
    public PlotModel? VoltagePlot { get; private set; }
    public string VoltageRecordSummary => VoltageRecord is not { } r ? "尚无完整电压记录。采集完成后显示波形，并可保存到工程。"
        : $"{r.Info.Device.DisplayName} · 完成于 {r.CompletedUtc.ToLocalTime():yyyy-MM-dd HH:mm:ss}\n" +
          $"请求 {r.Info.Settings.RequestedRateHz:G17} Hz；实际 {r.Info.ActualRateHz:G17} Hz；{r.Samples.Count} 点/通道；{r.DurationSeconds:G6} s。\n" +
          $"{r.Info.Settings.Channel1.PhysicalChannel} / {r.Info.Settings.Channel2.PhysicalChannel}；±10 V；IEPE 关闭；" +
          $"耦合 {r.Info.Settings.Channel1.Coupling} / {r.Info.Settings.Channel2.Coupling}。" +
          (r.HasOverload ? " 电压达到量程，疑似削顶。" : "") +
          (r.Samples.Count > 8192 ? " 图形按区间保留极值，工程保留全部样本。" : "");
    public RelayCommand RefreshVoltageDevicesCommand { get; private set; } = null!;
    public RelayCommand CaptureVoltageCommand { get; private set; } = null!;
    public RelayCommand StopVoltageCommand { get; private set; } = null!;

    private void InitializeVoltage()
    {
        RefreshVoltageDevicesCommand = new(() => _ = RefreshVoltageDevicesAsync(), () => !IsBusy);
        CaptureVoltageCommand = new(() => _ = CaptureVoltageAsync(), () => !IsBusy && SelectedVoltageDevice is { Capabilities.Supported: true, InputChannels.Count: >= 2 });
        StopVoltageCommand = new(CancelVoltage, () => voltageCancellation is not null);
    }
    private void RefreshVoltageCommands()
    {
        RefreshSignalCommands();
        RefreshVoltageDevicesCommand?.Refresh(); CaptureVoltageCommand?.Refresh(); StopVoltageCommand?.Refresh();
    }
    private static bool IsVoltageError(Exception e) => e is IOException or InvalidDataException or ArgumentException or InvalidOperationException or
        NotSupportedException or DllNotFoundException or EntryPointNotFoundException or BadImageFormatException or TimeoutException or AggregateException;
    private static string VoltageError(Exception e) => e is DllNotFoundException ? "未找到 NI-DAQmx 驱动，请安装驱动后重试。"
        : e is BadImageFormatException ? "驱动与进程位数不一致，需要 Windows x64 环境。"
        : e is AggregateException errors ? string.Join("；", errors.Flatten().InnerExceptions.Select(x => x.Message)) : e.Message;

    public async Task RefreshVoltageDevicesAsync(CancellationToken token = default)
    {
        if (IsBusy) return;
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
        voltageCancellation = cancellation; IsBusy = true; ErrorMessage = "";
        VoltageDeviceStatus = "正在检查 NI 设备…";
        try
        {
            var found = await Task.Run(voltageProvider.GetDevices, cancellation.Token);
            cancellation.Token.ThrowIfCancellationRequested();
            voltageDevices = found.Where(d => !d.IsSimulated).ToArray();
            VoltageDeviceStatus = voltageDevices.Count == 0 ? "未连接可用的 NI 模拟输入设备；可继续使用演示信号与工程回放。"
                : $"已发现 {voltageDevices.Count} 台设备；请查看所选设备的适配支持范围。";
        }
        catch (OperationCanceledException) { voltageDevices = Array.Empty<VoltageDevice>(); VoltageDeviceStatus = "已取消设备检查。"; }
        catch (Exception error) when (IsVoltageError(error))
        { voltageDevices = Array.Empty<VoltageDevice>(); VoltageDeviceStatus = "设备检查失败。"; ErrorMessage = VoltageError(error); }
        finally
        {
            voltageCancellation = null; IsBusy = false;
            Changed(nameof(VoltageDevices));
            SelectedVoltageDevice = voltageDevices.FirstOrDefault();
            RefreshVoltageCommands();
        }
    }

    public async Task CaptureVoltageAsync(CancellationToken token = default)
    {
        if (IsBusy) return;
        VoltageCaptureSettings settings;
        try
        {
            if (SelectedVoltageDevice is null) throw new ArgumentException("请先连接 USB-4431 并刷新设备。");
            settings = new(SelectedVoltageDevice.Name, new(VoltageChannel1, VoltageCoupling), new(VoltageChannel2, VoltageCoupling),
                double.Parse(VoltageRate, NumberStyles.Float, CultureInfo.InvariantCulture), int.Parse(VoltageCount, CultureInfo.InvariantCulture));
        }
        catch (Exception error) when (error is ArgumentException or FormatException or OverflowException)
        { ErrorMessage = "电压采集设置无效：" + error.Message; return; }
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
        voltageCancellation = cancellation; IsVoltageCapturing = true; Changed(nameof(IsVoltageCapturing)); Changed(nameof(DeviceStatus));
        IsBusy = true; ErrorMessage = ""; SelectedTab = 5; StatusText = "正在采集双通道原始电压…";
        try
        {
            var record = await Task.Run(() => new VoltageRecorder().CaptureAsync(voltageProvider, settings, cancellation.Token), cancellation.Token);
            cancellation.Token.ThrowIfCancellationRequested();
            RestoreVoltage(record); MarkProjectChanged();
            StatusText = "已获得完整电压记录；可保存工程。此记录尚未换算为力或加速度。";
        }
        catch (OperationCanceledException) { StatusText = "已停止电压采集，保留上一条完整记录。"; }
        catch (Exception error) when (IsVoltageError(error))
        {
            ErrorMessage = "电压采集失败：" + VoltageError(error);
            StatusText = "采集失败，保留上一条完整记录。";
            VoltageDeviceStatus = "请检查设备连接与配置，刷新设备后重试。";
        }
        finally
        {
            voltageCancellation = null; IsVoltageCapturing = false; Changed(nameof(IsVoltageCapturing)); Changed(nameof(DeviceStatus)); IsBusy = false;
        }
    }
    public void CancelVoltage() => voltageCancellation?.Cancel();
    private void RestoreVoltage(VoltageRecord? record)
    {
        VoltageRecord = record;
        VoltagePlot = record is null ? null : BuildVoltagePlot(record);
        Changed(nameof(VoltageRecord)); Changed(nameof(VoltagePlot)); Changed(nameof(VoltageRecordSummary));
    }
    private static PlotModel BuildVoltagePlot(VoltageRecord record)
    {
        var plot = new PlotModel { Title = "双通道原始电压", DefaultFont = "Microsoft YaHei UI", DefaultFontSize = 12,
            Background = OxyColors.White, Culture = CultureInfo.InvariantCulture };
        plot.Axes.Add(new LinearAxis { Position = AxisPosition.Bottom, Title = "相对首个样本时间 (s)" });
        plot.Axes.Add(new LinearAxis { Position = AxisPosition.Left, Title = "电压 (V)" });
        plot.Legends.Add(new Legend { LegendPosition = LegendPosition.TopRight, LegendPlacement = LegendPlacement.Outside,
            LegendOrientation = LegendOrientation.Horizontal });
        for (var channel = 0; channel < 2; channel++)
        {
            var line = new LineSeries { Title = channel == 0 ? record.Info.Settings.Channel1.PhysicalChannel : record.Info.Settings.Channel2.PhysicalChannel,
                Color = channel == 0 ? OxyColor.Parse("#2563A6") : OxyColor.Parse("#D07828"), StrokeThickness = 1 };
            double Value(int i) => channel == 0 ? record.Samples[i].Channel1Volts : record.Samples[i].Channel2Volts;
            var step = record.Samples.Count <= 8192 ? 1 : (int)Math.Ceiling(record.Samples.Count / 4096d);
            for (var start = 0; start < record.Samples.Count; start += step)
            {
                var end = Math.Min(start + step, record.Samples.Count);
                var min = start; var max = start;
                for (var i = start + 1; i < end; i++) { if (Value(i) < Value(min)) min = i; if (Value(i) > Value(max)) max = i; }
                foreach (var i in new[] { min, max }.Distinct().Order()) line.Points.Add(new DataPoint(record.TimeSeconds(i), Value(i)));
            }
            if (line.Points[0].X != 0) line.Points.Insert(0, new DataPoint(0, Value(0)));
            var last = record.Samples.Count - 1;
            if (line.Points[^1].X != record.TimeSeconds(last)) line.Points.Add(new DataPoint(record.TimeSeconds(last), Value(last)));
            plot.Series.Add(line);
        }
        return plot;
    }
}
