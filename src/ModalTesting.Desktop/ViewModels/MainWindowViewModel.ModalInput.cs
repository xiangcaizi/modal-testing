using System.Globalization;
using System.IO;
using System.Text.Json;
using ModalTesting.Core.Models;
using ModalTesting.Core.Signals;
using ModalTesting.Storage.Projects;
using ModalTesting.Storage.Signals;

namespace ModalTesting.Desktop.ViewModels;

public sealed partial class MainWindowViewModel
{
    public ModalInputDiagnosis? ModalInput { get; private set; }
    public bool CanReviewModalInput => !IsBusy && HasAdvancedScan;
    private bool CanCorrectModalInput => CanReviewModalInput && !SingleScanPending && !SingleCandidatePolicyPending;
    public bool CanExpandModalInput => CanCorrectModalInput && ModalInput is { } d && (d.CanExpandAnalysis || d.ExpandedTransfer is not null);
    public bool CanReturnModalInput => CanCorrectModalInput && CurrentSignalTransfer is not null;
    public bool CanPrepareFinerH1 => CanReturnModalInput && ModalInput?.SuggestedSegmentLength is not null;
    public string ModalInputSummary => ModalInput is not { } d ? "先完成单响应高级扫描，再检查输入。" :
        $"诊断绑定已计算频段 {d.Scan.Band[0].FrequencyHz:G7}—{d.Scan.Band[^1].FrequencyHz:G7} Hz，共 {d.Scan.Band.Count} 点；最大相邻频点间隔 {d.Spacing:G6} Hz。\n" +
        $"当前频响项提供 {d.Scan.Input.MinimumFrequencyHz:G7}—{d.Scan.Input.MaximumFrequencyHz:G7} Hz。" +
        (d.Transfer is { } t ? $"已保存 H1 谱上限 {t.Spectrum.Bins[^1].FrequencyHz:G7} Hz，其中可能包含力谱缺口。" : "导入 FRF 没有可追溯的时域分段设置。") +
        (SingleScanPending || SingleCandidatePolicyPending ? "\n存在未应用的扫描参数或规则；先完成扫描/评估，再执行修正。" : "");
    public string ModalInputCandidateEvidence => ModalInput is not { Candidate: { } p } d ? "当前扫描没有候选，不能据此推算共振带宽；请先检查原始频响和激励。" :
        $"当前候选 {p.FrequencyHz:G7} Hz · 阶次 {p.Order} · 阻尼 {p.DampingPercent:G5}%。\n" +
        $"估计共振半宽 ±{d.HalfWidth:G6} Hz，覆盖 {d.HalfWidthPoints} 个扫描频点；完整带宽相当于 {2 * d.HalfWidth / d.Spacing:G4} 个最大频率间隔。局部质量检查需要两侧各 {d.ReviewHalfWidth:G6} Hz。\n" +
        "以上基于当前候选，阻尼估计不可靠时建议也会变化；频点数检查不是精度保证。";
    public string ModalInputBandAdvice => ModalInput is not { Candidate: not null } d ? "请选择候选查看其频段覆盖。" : !d.NeedsCoverage ? "当前候选两侧满足局部检查的覆盖要求。" :
        $"两侧覆盖不足，估计至少需包含 {d.RequiredLow:G7}—{d.RequiredHigh:G7} Hz。\n" +
        (d.CanExpandAnalysis ? $"当前频响项已有数据：建议将分析范围扩展到 {d.SuggestedLow:G7}—{d.SuggestedHigh:G7} Hz。应用后需重新扫描。" :
        d.ExpandedTransfer is not null ? $"已保存 H1 谱包含所需连续有效数据：可新建 {d.SuggestedLow:G7}—{d.SuggestedHigh:G7} Hz 的频响项，无需重算时域记录。" :
        "现有输入无法完整覆盖建议范围，或保存谱中存在力谱缺口。不能靠扩大输入框或插值补足；返回原记录检查激励及分段，或取得更完整的 FRF。低于 0 Hz 的覆盖不能通过扩展得到。" );
    public string ModalInputResolutionAdvice
    {
        get
        {
            if (ModalInput is not { } d) return "";
            var status = d.NeedsResolution ? "估计带宽不足 5 个最大频率间隔，建议尝试更长分段复核。这是本辅助的保守目标，不改变候选推荐门槛。" : "当前候选未触发本辅助的频点过稀提示。";
            if (d.Transfer is not { } transfer) return status + "\n仅有 FRF 时，无法确认采样率、窗及分段时长；需从原分析系统导出更细频响。补零不增加真实测量信息。";
            var s = transfer.Spectrum.Source; var o = s.Options; var rate = s.Header.ActualRateHz;
            var text = $"{status}\n采样率 {rate:G7} Hz；当前 {o.SegmentLength} 点/段 = {o.SegmentLength / rate:G6} s；Δf = {rate / o.SegmentLength:G6} Hz。\n" +
                $"当前时间选段 {o.StartSample / rate:G6}—{(o.StartSample + o.SampleCount) / rate:G6} s；" +
                (s.Impacts is null ? $"{s.AverageCount} 段平均，重叠 {o.OverlapPercent}%，{o.Window} 窗。" : $"接受 {s.AverageCount} 次敲击，矩形窗。" );
            if (d.SuggestedSegmentLength is { } n)
                text += $"\n建议尝试 {n} 点/段 = {n / rate:G6} s；Δf = {rate / n:G6} Hz。" +
                    (d.SuggestedAverages is { } count ? $"现选段可用平均数变为 {count}；分段变长会减少平均数。" + (count < 2 ? "仅剩一段，相干将不可用。" : "重叠段并非独立试验。") :
                    "敲击片段变长后必须重新识别并接受；旧复核决定不继承，重叠/双击/尾部衰减需重新检查。" );
            else if (d.RequestedSegmentLength is { } requested)
                text += $"\n估计需至少 {requested} 点的受支持分段，但当前选段长度或软件分段上限不允许。返回原记录重新选段；记录不足时需补采。";
            return text + "\n建议按当前候选带宽估算，不等于真实分辨能力保证；窗函数和噪声仍会影响结果，补零不会补充测量信息。";
        }
    }
    public string ModalInputSourceAdvice => CurrentSignalTransfer is not { } t ? "此频响项没有原始信号关联。" :
        ProjectSignalRecords.FirstOrDefault(r => r.Value.Record.Id == t.Spectrum.Source.Header.Id) is not { } entry ? "工程未关联这份原始记录；可继续查看保存谱，需先将对应原记录加入工程才能重算。" :
        !File.Exists(entry.Value.Record.Path) ? "原始记录文件缺失；请在工程记录中定位原文件后再返回。已保存的 H1 和模态结果仍可查看。" :
        "原始记录已关联；打开时会再次核对身份及归档摘要。准备重算采用此 H1 的通道、灵敏度和时间选段。";
    public string ModalInputActionStatus => "修正前自动保留命名版本；扩展 H1 或重新计算后作为新频响项加入。完成新扫描后保留新版本，在 A/B 对照查看输入与参数。Ctrl+S 写入工程。";
    public string ModalInputNoiseAdvice
    {
        get
        {
            var evidence = AdvancedCandidate?.SingleReview?.Response;
            var text = evidence is null ? "当前候选尚无可用的逐阶重构与噪声依据。" :
                evidence.NoiseUnavailable.Length > 0 ? "噪声依据不可用：" + evidence.NoiseUnavailable :
                $"当前候选模态/噪声 {evidence.ModalToNoiseRatio:G5}（门槛 ≥5），残差/噪声 {evidence.ResidualToNoiseRatio:G5}（门槛 ≤2.5）。有效平均 {evidence.EffectiveAverages:G5}。";
            return text + "\n" + (AdvancedModal?.CandidateReview?.Data.Options.NoiseAssumptionsConfirmed == true
                ? "当前采用 H1 局部噪声判据，需相邻两阶同时取得支持。"
                : "当前未采用 H1 局部噪声判据；这里的噪声信息仅供查看，不作为当前拒绝原因。") +
                "\n检查原记录的静置背景、激励强度、削顶和敲击衰减；结合重复测量判断问题是否持续。需要 H1 自谱、互谱及平均来源，仅有 FRF 曲线不能推断噪声依据。" +
                "\n增加平均次数不保证弱模态可识别；更长分段也可能减少平均次数。这里不自动滤波，也不能据此确认传感器或接线故障。";
        }
    }

    private void RefreshModalInputDiagnosis()
    {
        var scan = AdvancedModal;
        ModalInput = scan is null || (CurrentSignalTransfer is { } t && !scan.Input.Samples.SequenceEqual(t.Response.Samples)) ? null :
            new(scan, AdvancedCandidate?.Pole is { } p && scan.Poles.Contains(p) ? p : null, CurrentSignalTransfer);
        NotifyModalInput();
    }
    private void NotifyModalInput()
    {
        foreach (var name in new[] { nameof(ModalInput), nameof(CanReviewModalInput), nameof(CanExpandModalInput), nameof(CanReturnModalInput), nameof(CanPrepareFinerH1),
            nameof(ModalInputSummary), nameof(ModalInputCandidateEvidence), nameof(ModalInputBandAdvice), nameof(ModalInputResolutionAdvice), nameof(ModalInputSourceAdvice), nameof(ModalInputNoiseAdvice) }) Changed(name);
    }
    private bool RetainModalInputBaseline()
    {
        if (AnalysisVersions.Any(v => ReferenceEquals(v.Single, AdvancedModal))) return true;
        var previous = analysisVersionName; var i = 1;
        do { analysisVersionName = $"输入修正前 {i++}"; } while (AnalysisVersions.Any(v => v.Name == analysisVersionName));
        try { return SaveSingleAnalysisVersion(); }
        finally { analysisVersionName = previous; Changed(nameof(AnalysisVersionName)); }
    }
    public bool ApplyModalInputBand()
    {
        if (!CanExpandModalInput || ModalInput is not { } d) return false;
        if (d.ExpandedTransfer is not null && measurements.Count >= ModalProject.MaximumMeasurements)
        { ErrorMessage = "频响项已达上限，无法新建扩展频响。"; return false; }
        if (!RetainModalInputBaseline()) return false;
        if (d.ExpandedTransfer is { } expanded)
        {
            var definition = CurrentMeasurement!; var stem = definition.Name[..Math.Min(50, definition.Name.Length)] + " · 扩展频段";
            var name = stem; var i = 2; while (measurements.Any(m => string.Equals(m.Definition.Name, name, StringComparison.OrdinalIgnoreCase))) name = stem + " " + i++;
            var added = new Measurement(new(Guid.NewGuid(), name, definition.Response, definition.Excitation),
                new(expanded.Response, view: new(d.SuggestedLow, d.SuggestedHigh, CurveKind.Magnitude), signalTransfer: expanded));
            CommitCurrentMeasurement(); measurements.Add(added); LoadMeasurement(added);
            AnalysisSource = MultiSources[0]; AnalysisMethod = AnalysisMethods.Single(m => m.Kind == AnalysisFitKind.Advanced);
            AdvancedIdentification = ModalIdentificationMethods.Single(m => m.Method == d.Scan.Options.Method);
            AdvancedLowOrder = d.Scan.Options.MinimumOrder.ToString(CultureInfo.InvariantCulture); AdvancedHighOrder = d.Scan.Options.MaximumOrder.ToString(CultureInfo.InvariantCulture);
            AdvancedFrequencyTolerance = (100 * d.Scan.Options.FrequencyTolerance).ToString("G17", CultureInfo.InvariantCulture);
            AdvancedDampingTolerance = (100 * d.Scan.Options.DampingTolerance).ToString("G17", CultureInfo.InvariantCulture);
            RestoreCandidateRange(0, d.Scan.Options.DampingRange);
        }
        AnalysisMinimum = d.SuggestedLow.ToString("G17", CultureInfo.InvariantCulture); AnalysisMaximum = d.SuggestedHigh.ToString("G17", CultureInfo.InvariantCulture);
        RefreshAnalysisState(); MarkProjectChanged(); ErrorMessage = "";
        StatusText = "已应用建议频段，请重新识别。原频响与此前结果已保留。";
        return true;
    }

    public async Task<bool> ReturnModalInputSourceAsync(bool prepareFiner, Func<string, bool>? confirmReplace = null)
    {
        if (!CanReturnModalInput || prepareFiner && !CanPrepareFinerH1 || CurrentSignalTransfer is not { } input) return false;
        var source = input.Spectrum.Source;
        var entry = ProjectSignalRecords.FirstOrDefault(r => r.Value.Record.Id == source.Header.Id);
        if (entry is null) { ErrorMessage = "工程中没有对应原始记录，请先将该记录加入工程。"; return false; }
        if (prepareFiner && frequencyDrafts.TryGetValue(source.Header.Id, out var old) && !old.IsAddedToProject &&
            (confirmReplace is null || !confirmReplace("准备更长分段会替换这份记录尚未加入工程的 H1 草稿，包括复核决定和结果。已归档频响与历史版本保留。继续？"))) return false;
        var options = source.Options with { SegmentLength = prepareFiner ? ModalInput!.SuggestedSegmentLength!.Value : source.Options.SegmentLength };
        using var cancel = new CancellationTokenSource(); projectCancellation = cancel; IsBusy = true; ErrorMessage = ""; StatusText = "正在核对并读取 H1 对应原始记录，可取消…";
        SignalFileReader? reader = null;
        try
        {
            reader = await Task.Run(() => ProjectStore.OpenArchivedSignalAsync(entry.Value, cancel.Token));
            if (JsonSerializer.Serialize(reader.Header) != JsonSerializer.Serialize(source.Header) || reader.SampleCount != source.Footer.SampleCount)
                throw new ArgumentException("原始记录与 H1 保存来源不一致，未改变分析设置。");
            options.Validate(reader.SampleCount, reader.Header.Channels.Count); cancel.Token.ThrowIfCancellationRequested();
            IsBusy = false;
            if (prepareFiner && !RetainModalInputBaseline()) return false;
            AttachSignal(reader); reader = null; SelectedProjectSignal = entry;
            signalDraftRestoring = true;
            try
            {
                var rate = source.Header.ActualRateHz;
                signalStart = (options.StartSample / rate).ToString("G17", CultureInfo.InvariantCulture);
                signalEnd = ((options.StartSample + options.SampleCount) / rate).ToString("G17", CultureInfo.InvariantCulture);
                signalChannel = options.Channel; signalLength = options.SegmentLength.ToString(CultureInfo.InvariantCulture);
                signalOverlap = options.OverlapPercent; signalRemoveMean = options.RemoveMean; signalWindow = SignalWindows.Single(w => w.Kind == options.Window);
                RestoreSignalCalibrations(options.Calibrations);
                foreach (var name in new[] { nameof(SignalStartSeconds), nameof(SignalEndSeconds), nameof(SelectedSignalChannel), nameof(SignalSegmentLength), nameof(SignalOverlap), nameof(SignalRemoveMean), nameof(SignalWindow) }) Changed(name);
                InvalidateSignalResult();
            }
            finally { signalDraftRestoring = false; }
            CaptureSignalDraft();
            if (prepareFiner)
            {
                var editor = new SignalTransferEditorModel(this, source.Header, options) { ReferenceIndex = options.Channel };
                foreach (var response in editor.Responses) response.Included = response.Index == source.ResponseChannel;
                if (source.Impacts is { } impacts)
                {
                    editor.AnalysisMode = 1; editor.ImpactThreshold = impacts.Settings.TriggerNewtons.ToString("G17", CultureInfo.InvariantCulture);
                    editor.ImpactPreTrigger = impacts.Settings.PreTriggerSamples.ToString(CultureInfo.InvariantCulture);
                    editor.ImpactTail = impacts.Settings.TailRatioLimit.ToString("G17", CultureInfo.InvariantCulture);
                    editor.ImpactPreLimit = impacts.Settings.PreTriggerRatioLimit.ToString("G17", CultureInfo.InvariantCulture);
                }
                RegisterFrequencyDraft(editor); transferDraft = editor; transferRecordTitle = SignalRecordTitle; frequencySource = FrequencySourceKind.SignalRecord;
                RefreshFrequencyWorkspace(); SelectedTab = 4; MarkWorkbenchChanged();
                StatusText = "已按保存来源准备更长分段。复核后计算 H1，并作为新频响项加入工程；原项及修正前版本保留。";
            }
            else { SelectedTab = 10; StatusText = "已返回对应原记录并恢复该 H1 的时间段、分段和换算设置；可调整后重新准备频响分析。"; }
            return true;
        }
        catch (OperationCanceledException) { StatusText = "已取消返回来源。"; return false; }
        catch (Exception e) when (IsSignalError(e)) { ErrorMessage = "无法返回 H1 来源：" + e.Message; return false; }
        finally { reader?.Dispose(); projectCancellation = null; IsBusy = false; NotifyModalInput(); }
    }

    public string VersionInputComparison => $"A：{DescribeVersionInput(versionA)}\n\nB：{DescribeVersionInput(versionB)}\n\n分段、频段或来源变化时，整段误差不能直接用大小判定优劣；不同输入不自动配对候选或叠加曲线。";
    private static string DescribeVersionInput(ModalAnalysisVersion? version)
    {
        if (version?.Single is not { } scan) return "请选择单响应高级版本。";
        var text = $"{version.Name} · 扫描 {scan.Band[0].FrequencyHz:G7}—{scan.Band[^1].FrequencyHz:G7} Hz / {scan.Band.Count} 点";
        var spacing = scan.Band.Zip(scan.Band.Skip(1), (a, b) => b.FrequencyHz - a.FrequencyHz).Max();
        text += $"；最大频点间隔 {spacing:G6} Hz。";
        if (version.Snapshot.SelectedMeasurement.Data.SignalTransfer?.Spectrum.Source is not { } s) return text + "\n导入 FRF，无时域分段信息。";
        return text + $"\n记录 {s.Header.Id}；参考 {s.Header.Channels[s.Options.Channel].Name} / 响应 {s.Header.Channels[s.ResponseChannel].Name}。\n" +
            $"采样率 {s.Header.ActualRateHz:G7} Hz；{s.Options.SegmentLength} 点/段 = {s.Options.SegmentLength / s.Header.ActualRateHz:G6} s；" +
            (s.Impacts is null ? $"{s.AverageCount} 段平均，{s.Options.Window} 窗，重叠 {s.Options.OverlapPercent}%。" : $"接受 {s.AverageCount} 次敲击。" );
    }
}
