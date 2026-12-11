using ModalTesting.Core.Signals;
using ModalTesting.Storage.Signals;

namespace ModalTesting.Desktop.ViewModels;

public sealed partial class MainWindowViewModel
{
    private readonly ISignalSpaceProbe signalSpaceProbe;
    private SignalStorageStatus? signalStorage;
    private bool signalEnding;
    private bool splitSignalChannels = true;
    private SignalCaptureProgress? lastCapturePreview;
    private string[] signalLiveChannelNames = [];
    private int signalPreviewGroup;
    private int signalPreviewGroupSize = 4;
    public IReadOnlyList<SignalChannelChoice> SignalPreviewGroups => Enumerable.Range(0, ((lastCapturePreview?.Preview?.Channels.Count ?? SignalCaptureSetup.Channels.Count) + signalPreviewGroupSize - 1) / signalPreviewGroupSize)
        .Select(i => new SignalChannelChoice(i, signalPreviewGroupSize == 1
            ? $"预览 {i + 1} · {SignalPreviewChannelName(i)}"
            : $"预览通道 {i * signalPreviewGroupSize + 1}—{Math.Min((i + 1) * signalPreviewGroupSize, lastCapturePreview?.Preview?.Channels.Count ?? SignalCaptureSetup.Channels.Count)}")).ToArray();
    // Labels and channel count must describe the same context. An empty/failed attempt has no captured preview.
    private string SignalPreviewChannelName(int index) => lastCapturePreview is null
        ? SignalCaptureSetup.Channels[index].Name : signalLiveChannelNames.ElementAtOrDefault(index) ?? $"通道 {index + 1}";
    public void SetSignalPreviewHeight(double height)
    {
        if (!double.IsFinite(height) || height <= 0) return;
        var size = Math.Clamp((int)((height - 60) / 85), 1, 4);
        if (size == signalPreviewGroupSize) return;
        var first = signalPreviewGroup * signalPreviewGroupSize;
        signalPreviewGroupSize = size; signalPreviewGroup = first / size;
        Changed(nameof(SignalPreviewGroups)); Changed(nameof(SelectedSignalPreviewGroup)); Changed(nameof(HasMultipleSignalPreviewGroups));
        if (lastCapturePreview is { } progress) { SignalLivePlot = LiveSignalPlot(progress); Changed(nameof(SignalLivePlot)); }
    }
    public bool HasMultipleSignalPreviewGroups => SignalPreviewGroups.Count > 1;
    public int SelectedSignalPreviewGroup
    {
        get => signalPreviewGroup;
        set { if (value < 0 || value >= SignalPreviewGroups.Count || !Set(ref signalPreviewGroup, value)) return;
            if (lastCapturePreview is { } progress) { SignalLivePlot = LiveSignalPlot(progress); Changed(nameof(SignalLivePlot)); } }
    }
    private void NotifySignalPreviewGroups()
    { signalPreviewGroup = 0; Changed(nameof(SignalPreviewGroups)); Changed(nameof(SelectedSignalPreviewGroup)); Changed(nameof(HasMultipleSignalPreviewGroups)); }
    public bool SplitSignalChannels
    {
        get => splitSignalChannels;
        set
        {
            if (!Set(ref splitSignalChannels, value)) return;
            if (lastCapturePreview is { } progress)
            { SignalLivePlot = LiveSignalPlot(progress); Changed(nameof(SignalLivePlot)); }
        }
    }
    private string signalCaptureState = "待开始", signalCapturePath = "选择文件后显示保存位置";
    public string SignalCaptureState { get => signalCaptureState; private set => Set(ref signalCaptureState, value); }
    public string SignalCapturePath { get => signalCapturePath; private set { if (Set(ref signalCapturePath, value)) Changed(nameof(HasSignalCapturePath)); } }
    public bool HasSignalCapturePath => System.IO.Path.IsPathFullyQualified(signalCapturePath);
    public bool SignalSpaceWarning => signalStorage?.Health is SignalStorageHealth.Warning or SignalStorageHealth.Stop;
    public string SignalSpaceSummary => signalStorage is null ? "开始前检查可用空间与写入权限。"
        : signalStorage.AvailableBytes is not { } free ? "可用空间：无法读取 · 已请求结束录制"
        : $"剩余 {FormatSignalBytes(free)} · 预计还可录制 {FormatSignalDuration(signalStorage.RemainingSeconds ?? 0)}（估算）";
    public string SignalSpaceDetail => signalStorage?.Message ?? "保留 256 MiB；空间偏低时预警，达到保留阈值时自动停止并保存。";
    private static string FormatSignalBytes(long bytes) => bytes >= 1024L * 1024 * 1024
        ? $"{bytes / (1024d * 1024 * 1024):F2} GiB" : $"{bytes / (1024d * 1024):F2} MiB";
    private static string FormatSignalDuration(double seconds) => seconds >= 86400 ? $"{seconds / 86400:F1} 天"
        : seconds >= 3600 ? $"{seconds / 3600:F1} 小时" : seconds >= 60 ? $"{seconds / 60:F1} 分钟" : $"{seconds:F0} 秒";
    private void NotifySignalStorage()
    {
        Changed(nameof(SignalLiveSummary)); Changed(nameof(SignalSpaceSummary)); Changed(nameof(SignalSpaceDetail)); Changed(nameof(SignalSpaceWarning));
    }
    private void ApplyCaptureProgress(SignalCaptureProgress progress)
    {
        ApplyIepeDiagnostics(progress.IepeDiagnostics);
        signalWritten = progress.SampleCount; signalLiveRate = progress.ActualRateHz; signalStorage = progress.Storage;
        if (progress.Preview is { Channel1.Count: > 0 }) { lastCapturePreview = progress; SignalLivePlot = LiveSignalPlot(progress); Changed(nameof(SignalLivePlot)); }
        if (progress.Phase == SignalCapturePhase.Finalizing && !signalEnding)
        {
            signalEnding = true;
            // Automatic storage stops must refresh the same bindings and commands as a manual stop,
            // even while the recorder is still draining data or releasing the source.
            NotifyLiveImpacts();
        }
        var settling = progress.SampleCount == 0 && SignalCaptureSetup.Channels.Any(c => c.Input?.ExcitationAmps > 0);
        SignalCaptureState = signalEnding ? "正在结束保存" : settling ? "等待传感器稳定（5 秒）" : "正在采集";
        SignalStatus = signalEnding ? (progress.Message.Length > 0 ? progress.Message : "正在停止采集并完成已有数据保存，请稍候。")
            : settling ? "已配置 IEPE，等待 5 秒后开始记录；现在请勿敲击，可随时停止。" : "持续记录原始电压；预览为最近 5 秒。点击“停止并保存”结束。";
        StatusText = SignalStatus; StopSignalCommand.Refresh(); NotifySignalStorage();
        if (IsLiveImpactMode && liveImpactProgress is { } live && !signalEnding) ApplyLiveImpactProgress(live);
    }
}

/// <summary>At most one queued UI callback and one latest snapshot, even when rendering is stalled.</summary>
internal sealed class SignalCaptureProgressRelay(Action<SignalCaptureProgress> apply) : IProgress<SignalCaptureProgress>, IDisposable
{
    private readonly SynchronizationContext context = SynchronizationContext.Current ?? new SynchronizationContext();
    private readonly object gate = new();
    private SignalCaptureProgress? latest;
    private bool queued, closed;
    public void Report(SignalCaptureProgress value)
    {
        lock (gate)
        {
            if (closed) return;
            latest = value;
            if (queued) return;
            queued = true;
        }
        context.Post(_ => Flush(), null);
    }
    public void Flush()
    {
        SignalCaptureProgress? value;
        lock (gate) { value = closed ? null : latest; latest = null; queued = false; }
        if (value is not null) apply(value);
    }
    public void Dispose() { lock (gate) { closed = true; latest = null; } }
}
