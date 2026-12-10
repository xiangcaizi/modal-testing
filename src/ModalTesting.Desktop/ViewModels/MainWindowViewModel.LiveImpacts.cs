using System.Globalization;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Signals;
using ModalTesting.Numerics.Signals;

namespace ModalTesting.Desktop.ViewModels;

public sealed record ImpactResolutionChoice(int Samples, string Label);

public sealed partial class MainWindowViewModel
{
    private LiveImpactCaptureDraft liveImpactDraft = new();
    private LiveImpactSignalSource? activeLiveImpacts;
    private LiveImpactProgress? liveImpactProgress;
    public IReadOnlyList<string> SignalCaptureModes { get; } = ["连续记录 · 手动停止", "实时敲击 · 合格次数达标后完成"];
    public int SignalCaptureMode { get => liveImpactDraft.Enabled ? 1 : 0; set { if (value is 0 or 1) EditLiveImpact(liveImpactDraft with { Enabled = value == 1 }); } }
    public bool IsLiveImpactMode => liveImpactDraft.Enabled;
    public string LiveImpactTarget { get => liveImpactDraft.TargetCount; set => EditLiveImpact(liveImpactDraft with { TargetCount = value }); }
    public string LiveImpactLength { get => liveImpactDraft.SegmentLength; set => EditLiveImpact(liveImpactDraft with { SegmentLength = value }); }
    private double? ActiveImpactRate => IsSignalRecording ? activeLiveImpacts?.Header.ActualRateHz : null;
    public string LiveImpactResolutionLabel => "频率间隔 / 单次时长" + (ActiveImpactRate.HasValue ? "（实际）" : "（预计）");
    public IReadOnlyList<ImpactResolutionChoice> LiveImpactResolutions
    {
        get
        {
            if (!TryCaptureRate(out var rate, out _)) return [];
            rate = ActiveImpactRate ?? rate;
            return Enumerable.Range(8, 8).Select(power => 1 << power)
                .Select(n => new ImpactResolutionChoice(n, $"{rate / n:G4} Hz · {n / rate:G4} 秒")).ToArray();
        }
    }
    public int? LiveImpactResolutionSamples
    {
        get => int.TryParse(LiveImpactLength, out var n) ? n : null;
        set
        {
            if (value is not { } n || !LiveImpactResolutions.Any(r => r.Samples == n)) return;
            var pre = int.TryParse(LiveImpactPreTrigger, out var p) && p > n / 2 ? (n / 2).ToString(CultureInfo.InvariantCulture) : LiveImpactPreTrigger;
            EditLiveImpact(liveImpactDraft with { SegmentLength = n.ToString(CultureInfo.InvariantCulture), PreTrigger = pre });
        }
    }
    public string LiveImpactThreshold { get => liveImpactDraft.Threshold; set => EditLiveImpact(liveImpactDraft with { Threshold = value }); }
    public string LiveImpactPreTrigger { get => liveImpactDraft.PreTrigger; set => EditLiveImpact(liveImpactDraft with { PreTrigger = value }); }
    public string LiveImpactTailLimit { get => liveImpactDraft.TailLimit; set => EditLiveImpact(liveImpactDraft with { TailLimit = value }); }
    public string LiveImpactPreLimit { get => liveImpactDraft.PreLimit; set => EditLiveImpact(liveImpactDraft with { PreLimit = value }); }
    public string SignalCaptureSubtitle => IsLiveImpactMode ? "合格次数达标后自动计算频响；失败敲击不计数，继续补敲。" : "持续记录，停止后保存。";
    public string SignalStartLabel => IsLiveImpactMode ? "开始敲击测试…" : "开始采集…";
    public string LiveImpactSetupError
    {
        get
        {
            if (!IsLiveImpactMode) return "";
            try { _ = ReadLiveImpactSettings(); return ""; }
            catch (Exception e) when (IsSignalError(e)) { return e.Message; }
        }
    }
    private LiveImpactCaptureSettings ReadLiveImpactSettings()
    {
        var settings = liveImpactDraft.Parse();
        var (reference, _) = settings.Channels(SignalCaptureSetup);
        if (SelectedVoltageDevice is { Capabilities.Supported: true } device &&
            settings.Quality.TriggerNewtons >= device.Capabilities.InputRangeVolts * SignalCaptureSetup.Channels[reference].Sensor!.Calibration.ScalePerVolt())
            throw new ArgumentException("触发力必须小于参考通道的量程，请降低触发力或检查力锤灵敏度。");
        return settings;
    }
    public string LiveImpactTiming
    {
        get
        {
            if (!int.TryParse(LiveImpactLength, out var n) || n <= 0 || !int.TryParse(LiveImpactPreTrigger, out var pre) ||
                !TryCaptureRate(out var rate, out _)) return "填写参数后显示时长与频率间隔。";
            rate = ActiveImpactRate ?? rate;
            return (ActiveImpactRate.HasValue ? "按实际采样率：" : "按请求采样率预计：") +
                $"每次记录 {n / rate:G4} 秒 · 敲击间隔至少约 {n / rate:G4} 秒";
        }
    }
    public string LiveImpactChannelSummary => string.Join("\n", SignalCaptureSetup.Channels.Where(c => c.Role != SignalChannelRole.General)
        .Select(c => $"{(c.Role == SignalChannelRole.Reference ? "力参考" : "响应")}：{c.Name} · {c.InputChannel ?? "待绑定"}"));
    private string LiveImpactTargetText => int.TryParse(LiveImpactTarget, NumberStyles.Integer, CultureInfo.InvariantCulture, out var count) && count is >= 2 and <= 100
        ? count.ToString(CultureInfo.InvariantCulture) : "—";
    public string LiveImpactCount => $"合格 {liveImpactProgress?.Accepted ?? 0} / {liveImpactProgress?.Target.ToString(CultureInfo.InvariantCulture) ?? LiveImpactTargetText} 次" +
        (liveImpactProgress is { Candidates.Count: > 0 } p ? $" · 排除 {p.Candidates.Count(c => c.Decision == ImpactDecision.Rejected)} 次" : "");
    public string LiveImpactInstruction => IsSignalRecording && signalEnding ? "正在保存，请勿继续敲击。"
        : liveImpactProgress is null && IsSignalRecording ? "正在准备采集，等待就绪提示；现在请勿敲击。"
        : liveImpactProgress is null && IsBusy ? "正在处理，请稍候。"
        : liveImpactProgress is null ? LiveImpactSetupError.Length > 0 || SignalCaptureRateError.Length > 0 || SignalCaptureSetupError.Length > 0
            ? "请先完成左侧参数设置，再开始敲击测试。"
            : SelectedVoltageDevice?.Capabilities.Supported != true ? "请先连接并选择支持的采集设备。" : "点击开始，等待就绪提示。"
        : !IsSignalRecording ? liveImpactProgress.TargetReached ? "本次采集已结束，合格次数已达标。" : "本次采集已结束，合格次数未达标。"
        : signalEnding || liveImpactProgress.TargetReached ? "正在保存，请勿继续敲击。"
        : liveImpactProgress.Capturing ? LiveImpactRemainingText
        : $"可继续敲击，还需 {Math.Max(0, liveImpactProgress.Target - liveImpactProgress.Accepted)} 次合格敲击。";
    private string LiveImpactRemainingText => liveImpactProgress?.TriggerSample is { } trigger && ActiveImpactRate is double rate && rate > 0 && int.TryParse(LiveImpactLength, out var n)
        ? $"正在记录与检查，请勿敲击 · 还需约 {Math.Max(0, (trigger + n - liveImpactProgress.Samples) / rate):F1} 秒"
        : "正在记录，请勿敲击。";
    public string LiveImpactLastResult => liveImpactProgress?.Candidates.LastOrDefault() is not { } c ? ""
        : c.Decision == ImpactDecision.Accepted ? "上一击已接受。" : "上一击未计入合格次数：" + c.Reason;
    public IReadOnlyList<string> LiveImpactHistory => liveImpactProgress?.Candidates.Select((c, i) =>
        $"{i + 1:00} · {(c.Decision == ImpactDecision.Accepted ? "合格" : "排除")} · {(c.Decision == ImpactDecision.Accepted ? c.Quality : c.Reason)}").ToArray() ?? [];
    public RelayCommand UndoLiveImpactCommand { get; private set; } = null!;
    private void InitializeLiveImpacts() => UndoLiveImpactCommand = new(() =>
    {
        if (liveImpactProgress?.Candidates.LastOrDefault(c => c.Decision == ImpactDecision.Accepted) is { } candidate)
            activeLiveImpacts?.UndoAccepted(candidate.TriggerSample);
    }, () => IsSignalRecording && !signalEnding && activeLiveImpacts is not null && liveImpactProgress is { TargetReached: false, Accepted: > 0 });
    private void EditLiveImpact(LiveImpactCaptureDraft draft)
    {
        if (IsBusy || draft == liveImpactDraft) return;
        liveImpactDraft = draft; liveImpactProgress = null;
        if (draft.Enabled) SetModalWorkflow(true);
        NotifyLiveImpacts(); MarkWorkbenchChanged();
    }
    private void NotifyLiveImpacts()
    {
        foreach (var name in new[] { nameof(SignalCaptureMode), nameof(IsLiveImpactMode), nameof(LiveImpactTarget), nameof(LiveImpactLength),
            nameof(LiveImpactThreshold), nameof(LiveImpactPreTrigger), nameof(LiveImpactTailLimit), nameof(LiveImpactPreLimit),
            nameof(SignalCaptureSubtitle), nameof(SignalStartLabel), nameof(LiveImpactSetupError), nameof(LiveImpactTiming),
            nameof(LiveImpactResolutionSamples), nameof(LiveImpactChannelSummary), nameof(LiveImpactCount), nameof(LiveImpactInstruction), nameof(LiveImpactLastResult), nameof(LiveImpactHistory), nameof(CanStartSignalRecording), nameof(SignalStartBlockReason) }) Changed(name);
        UndoLiveImpactCommand?.Refresh();
    }
    private void ApplyLiveImpactProgress(LiveImpactProgress value)
    {
        if (liveImpactProgress is null) NotifyLiveImpactRate();
        liveImpactProgress = value;
        if (IsSignalRecording && !signalEnding)
        {
            SignalCaptureState = value.TargetReached ? "敲击达标 · 正在保存" : value.Capturing ? "已触发 · 请勿敲击" : "等待敲击";
            SignalStatus = LiveImpactCount + " · " + LiveImpactInstruction; StatusText = SignalStatus;
        }
        NotifyLiveImpacts();
    }
    private void NotifyLiveImpactRate()
    {
        Changed(nameof(LiveImpactResolutionLabel)); Changed(nameof(LiveImpactResolutions));
        Changed(nameof(LiveImpactResolutionSamples)); Changed(nameof(LiveImpactTiming));
    }
    private async Task CompleteLiveImpactAsync(LiveImpactSignalSource live, SignalCaptureOutcome outcome)
    {
        if (signalReader is not { } reader || reader.Header.Id != live.Header.Id) return;
        var settings = live.Settings;
        SignalSegmentLength = settings.SegmentLength.ToString(CultureInfo.InvariantCulture);
        AddCurrentSignalToProject();
        if (ShowAddCurrentSignalToProject || reader.SampleCount < settings.SegmentLength)
        {
            liveImpactProgress = new(reader.SampleCount, settings.TargetCount, false, false, []);
            SignalStatus = ShowAddCurrentSignalToProject ? "原始记录已保存，但无法加入工程；请检查工程记录容量。" : "原始记录已保存，尚无完整敲击段；可以重新开始测试。";
            StatusText = SignalStatus; NotifyLiveImpacts(); return;
        }
        var options = settings.Options(reader.Header, reader.SampleCount);
        using var cancel = new CancellationTokenSource(); signalCancellation = cancel; IsBusy = true;
        var progress = BeginSignalProgress("复核已保存的敲击片段");
        try
        {
            // The file is authoritative: never publish acceptance for data that failed to reach disk.
            var review = await Task.Run(() => new SignalImpactAnalyzer().DetectAsync(reader, options, settings.Responses(reader.Header), settings.Quality, cancel.Token, progress));
            var decisions = live.Candidates.ToDictionary(c => c.TriggerSample);
            review = new(review.Settings, review.Responses, review.Candidates.Select(c =>
                decisions.TryGetValue(c.TriggerSample, out var decision) && decision.SampleFingerprint == c.SampleFingerprint && decision.Flags == c.Flags
                    ? c with { Decision = decision.Decision, Reason = decision.Reason } : c).ToArray());
            cancel.Token.ThrowIfCancellationRequested();
            var editor = new SignalTransferEditorModel(this, reader.Header, options);
            editor.RestoreImpacts(review); RegisterFrequencyDraft(editor);
            transferDraft = editor; transferRecordTitle = SignalRecordTitle; frequencySource = FrequencySourceKind.SignalRecord;
            RefreshFrequencyWorkspace(); SelectedTab = 4; MarkWorkbenchChanged();
            liveImpactProgress = new(reader.SampleCount, settings.TargetCount, false, review.AcceptedCount >= settings.TargetCount, review.Candidates);
            if (outcome.Completion == SignalCompletion.SourceEnded && live.TargetReached && review.AcceptedCount >= settings.TargetCount)
            {
                SignalCaptureState = "敲击达标 · 正在计算 H1";
                var spectra = await Task.Run(() => new SignalImpactAnalyzer().AnalyzeAsync(reader, options, review, cancel.Token, progress));
                cancel.Token.ThrowIfCancellationRequested(); editor.Publish(spectra); editor.TabIndex = 2;
                SignalCaptureState = "测试完成 · H1 已计算";
                SignalStatus = $"已完成 {review.AcceptedCount} 次合格敲击，自动计算 {spectra.Count} 路 H1 与相干；请检查有效频段，Ctrl+S 保存工程。";
            }
            else
            {
                editor.TabIndex = 1; editor.ImpactTabIndex = 1;
                var reason = outcome.Completion switch
                {
                    SignalCompletion.Interrupted => "采集中断",
                    SignalCompletion.Stopped => "手动停止",
                    _ => live.TargetReached ? "保存后复核未达标" : "数据源提前结束"
                };
                SignalCaptureState = (review.AcceptedCount < settings.TargetCount ? "未达标 · " : "已保存 · ") + reason;
                SignalStatus = $"本组提前结束（{reason}），保留 {review.AcceptedCount}/{settings.TargetCount} 次合格敲击及复核记录；未自动计算 H1。" +
                    (outcome.Message.Length > 0 ? "原因：" + outcome.Message : "可手动复核计算，或重新测试。");
                editor.Message = SignalStatus;
            }
            StatusText = SignalStatus; MarkWorkbenchChanged();
        }
        catch (OperationCanceledException) { SignalCaptureState = "已保存 · 自动分析取消"; SignalStatus = "已取消自动分析；原始记录已保存，已有复核草稿保留。"; StatusText = SignalStatus; }
        catch (Exception e) when (IsSignalError(e)) { ErrorMessage = e.Message; SignalCaptureState = "已保存 · 自动分析未完成"; SignalStatus = "原始记录已保存；自动分析未完成，可在后处理中继续。"; StatusText = SignalStatus; }
        finally { signalCancellation = null; EndSignalProgress(); IsBusy = false; if (outcome.Completion == SignalCompletion.Interrupted && iepeDiagnostics?.RequiresStop == true) SelectedTab = 9; NotifyLiveImpacts(); }
    }
}
