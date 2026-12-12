using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using ModalTesting.Core.Signals;
using ModalTesting.Numerics.Signals;
using ModalTesting.Storage.Signals;
using OxyPlot;
using OxyPlot.Legends;
using OxyPlot.Series;

namespace ModalTesting.Desktop.ViewModels;

public sealed class SignalRegionItem(SignalRegion definition, double rate, Func<bool> canEdit, Action changed) : INotifyPropertyChanged
{
    public SignalRegion Definition { get; private set; } = definition;
    public SignalAnalysisResult? Result { get; private set; }
    public string Name => Definition.Name;
    public Guid Id => Definition.Id;
    public string Note => Definition.Note;
    public string Range => $"{Definition.Options.StartSample / rate:G7}—{(Definition.Options.StartSample + Definition.Options.SampleCount) / rate:G7} s";
    public double Duration => Definition.Options.SampleCount / rate;
    public string Status => Result is null ? "待计算" : "已计算";
    public string Unit => Definition.Options.CalibrationForChannel().UnitLabel();
    public double? Mean => Result?.Statistics.Mean;
    public double? Rms => Result?.Statistics.Rms;
    public double? PeakToPeak => Result?.Statistics.PeakToPeak;
    public double? PeakHz { get; private set; }
    public string Quality => Result?.Quality is not { } q ? "待计算" : q.OverloadCount > 0 ? "疑似削顶" : q.H1RangeScreenCount > 0 ? "H1 量程余量不足" : q.IsConstant ? "恒定值"
        : q.NearLimitCount > 0 ? "接近量程" : q.HasDominantOffset ? "直流偏置突出" : "未触发质量提示";
    public bool Compare
    {
        get => Definition.Compare;
        set { if (canEdit() && value != Compare) { Definition = Definition with { Compare = value }; Notify(); changed(); } }
    }
    internal void Replace(SignalRegion value, SignalAnalysisResult? result)
    {
        Definition = value; SetResult(result);
    }
    internal void SetResult(SignalAnalysisResult? result)
    {
        Result = result; PeakHz = result is null ? null : SignalReadings.FindPeaks(result.Spectrum, 2, 0, result.Header.ActualRateHz / 2).FirstOrDefault()?.FrequencyHz;
        Notify();
    }
    public event PropertyChangedEventHandler? PropertyChanged;
    private void Notify() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(""));
}

public sealed partial class MainWindowViewModel
{
    public ObservableCollection<SignalRegionItem> SignalRegions { get; } = [];
    private SignalRegionItem? selectedSignalRegion;
    private string signalRegionName = "区段 1", signalRegionNote = "";
    private bool restoringSignalRegions;
    private SignalCurveChoice signalComparisonCurve = new(2, "功率谱密度");
    private SignalRegionCollection? pendingSignalCollection;
    public bool HasPendingSignalCollection => pendingSignalCollection is not null;
    public string SignalRegionName { get => signalRegionName; set { if (!IsBusy && value is not null && Set(ref signalRegionName, value)) NotifyRegionEditing(); } }
    public string SignalRegionNote { get => signalRegionNote; set { if (!IsBusy && value is not null && value.Length <= 1000 && Set(ref signalRegionNote, value)) NotifyRegionEditing(); } }
    public SignalRegionItem? SelectedSignalRegion
    {
        get => selectedSignalRegion;
        set
        {
            if (IsBusy || restoringSignalRegions || value is null || !SignalRegions.Contains(value) || ReferenceEquals(value, selectedSignalRegion)) return;
            selectedSignalRegion = value; Changed(nameof(SelectedSignalRegion)); LoadSignalRegion(value);
        }
    }
    public string SignalRegionNameError => string.IsNullOrWhiteSpace(signalRegionName) || signalRegionName.Trim().Length > 80 || signalRegionName.Any(char.IsControl)
        ? "请输入 1—80 字的区段名称。" : "";
    private bool RegionNameAvailable(SignalRegionItem? except) => SignalRegionNameError.Length == 0 &&
        !SignalRegions.Any(r => r != except && string.Equals(r.Name, signalRegionName.Trim(), StringComparison.OrdinalIgnoreCase));
    private bool RegionChannelAvailable(SignalRegionItem? except) => SignalRegions.Where(r => r != except).All(r => r.Definition.Options.Channel == signalChannel);
    public bool CanAddSignalRegion => CanAnalyzeSignal && SignalRegions.Count < SignalRegionGroup.MaximumRegions && RegionNameAvailable(null) && RegionChannelAvailable(null);
    public bool CanUpdateSignalRegion => CanAnalyzeSignal && selectedSignalRegion is not null && RegionNameAvailable(selectedSignalRegion) && RegionChannelAvailable(selectedSignalRegion);
    public bool CanRemoveSignalRegion => !IsBusy && selectedSignalRegion is not null;
    public bool CanSaveSignalRegions => !IsBusy && signalReader is not null && SignalRegions.Count > 0 && TrySignalBand(out _, out _);
    public bool CanComputeSignalRegions => !IsBusy && signalReader is not null && RegionSelectionError(false).Length == 0;
    public bool CanExportSignalComparison => !IsBusy && RegionSelectionError(true).Length == 0 && SignalBandComparison is not null;
    public string SignalRegionEditHint
    {
        get
        {
            if (!HasSignalRecording) return "先打开原始记录，再把左侧选区保存为命名区段。";
            if (!RegionChannelAvailable(selectedSignalRegion)) return "当前集合使用另一通道；本轮仅支持同一通道。";
            if (SignalRegionNameError.Length > 0) return SignalRegionNameError;
            if (!RegionNameAvailable(selectedSignalRegion)) return "名称已存在，请换一个名称。";
            if (selectedSignalRegion is { } selected)
            {
                try
                {
                    if (SignalOptions() != selected.Definition.Options || signalRegionName.Trim() != selected.Name || signalRegionNote != selected.Note)
                        return "编辑内容尚未更新到区段；更新参数后需重算。比较仍使用列表中的已保存参数。";
                }
                catch (Exception e) when (IsSignalError(e)) { return "左侧输入尚未完成；已保存区段及结果保留。"; }
                return "已载入选中区段；修改名称后可将当前选区添加为新区段。";
            }
            return "设置左侧时间范围和参数后，添加当前选段。最多保存 16 个区段。";
        }
    }
    public string SignalRegionPersistence => ProjectSignalRecords.Any(r => r.Value.Record.Id == signalReader?.Header.Id)
        ? "区段与分析设置随工程保存 (Ctrl+S)；分析集合用于可选交换。区段比较重开后需复算。"
        : signalWorkspaceStore is null || IsSignalWorkspaceReadOnly || !SignalRecords.Any(r => r.Record.Id == signalReader?.Header.Id)
        ? "区段仅在本次会话保留，请保存分析集合。集合含参数，重开后需复算。"
        : "区段参数随本机草稿自动保存；跨设备请同时携带原始记录和分析集合。重开后需复算。";
    public string SignalComparisonStatus { get; private set; } = "勾选 2—4 个区段后计算比较。";
    public PlotModel? SignalComparisonPlot { get; private set; }
    public IReadOnlyList<SignalRegionItem> SignalComparisonRows { get; private set; } = [];
    public SignalCurveChoice SignalComparisonCurve
    {
        get => SignalCurves.Single(c => c.Kind == signalComparisonCurve.Kind);
        set { if (!IsBusy && value is not null && SignalCurves.Contains(value) && Set(ref signalComparisonCurve, value)) RefreshSignalComparison(); }
    }

    private SignalRegionGroup? SnapshotSignalRegions() => SignalRegions.Count == 0 ? null
        : new(selectedSignalRegion?.Definition.Id, SignalRegions.Select(r => r.Definition).ToArray(),
            savedSignalBand is { } band ? band with { ReferenceId = signalBandReference } : null);
    private void RestoreSignalRegions(SignalRegionGroup? group)
    {
        restoringSignalRegions = true;
        try
        {
            SignalRegions.Clear(); selectedSignalRegion = null;
            if (group is not null)
            {
                group.Validate(signalReader!.SampleCount, signalReader.Header.ActualRateHz);
                foreach (var region in group.Regions) SignalRegions.Add(NewRegionItem(region));
                selectedSignalRegion = SignalRegions.FirstOrDefault(r => r.Definition.Id == group.ActiveId);
            }
            signalRegionName = selectedSignalRegion?.Name ?? "区段 1"; signalRegionNote = selectedSignalRegion?.Note ?? "";
            signalComparisonCurve = SignalCurves[2];
            RestoreSignalBand(group?.Band);
            Changed(nameof(SelectedSignalRegion)); Changed(nameof(SignalRegionName)); Changed(nameof(SignalRegionNote)); Changed(nameof(SignalComparisonCurve));
        }
        finally { restoringSignalRegions = false; }
        NotifyRegionEditing(); RefreshSignalComparison();
    }
    private SignalRegionItem NewRegionItem(SignalRegion definition) => new(definition, signalReader!.Header.ActualRateHz, () => !IsBusy, () =>
    { RefreshSignalComparison(); CaptureSignalDraft(); });
    public void AddSignalRegion()
    {
        if (!CanAddSignalRegion) return;
        var options = SignalOptions();
        var region = NewRegionItem(new(Guid.NewGuid(), signalRegionName.Trim(), signalRegionNote, options, SignalRegions.Count(r => r.Compare) < 4));
        if (SignalResult?.Options == options) region.SetResult(SignalResult);
        SignalRegions.Add(region); selectedSignalRegion = region; Changed(nameof(SelectedSignalRegion));
        if (SignalRegions.Count == 1) signalBandReference = region.Id;
        SignalRegionsChanged(); StatusText = "已添加区段；区段参数可保存为分析集合。";
    }
    public void UpdateSignalRegion()
    {
        if (!CanUpdateSignalRegion) return;
        var item = selectedSignalRegion!; var options = SignalOptions();
        var result = SignalResult?.Options == options ? SignalResult : item.Result?.Options == options ? item.Result : null;
        item.Replace(item.Definition with { Name = signalRegionName.Trim(), Note = signalRegionNote, Options = options }, result);
        SignalRegionsChanged(); StatusText = result is null ? "区段参数已更新，请重新计算。" : "区段已更新，参数一致的结果保留。";
    }
    public void RemoveSignalRegion()
    {
        if (!CanRemoveSignalRegion) return;
        SignalRegions.Remove(selectedSignalRegion!); selectedSignalRegion = null; Changed(nameof(SelectedSignalRegion));
        signalRegionName = Enumerable.Range(1, 17).Select(i => $"区段 {i}").First(n => SignalRegions.All(r => r.Name != n)); signalRegionNote = "";
        Changed(nameof(SignalRegionName)); Changed(nameof(SignalRegionNote)); SignalRegionsChanged();
        StatusText = "已移除区段，原始记录未改变。";
    }
    public void RecallSelectedSignalRegion() { if (!IsBusy && selectedSignalRegion is { } item) LoadSignalRegion(item); }
    private void SignalRegionsChanged() { RefreshSignalComparison(); CaptureSignalDraft(); NotifyRegionEditing(); }
    private void NotifyRegionEditing()
    {
        foreach (var name in new[] { nameof(CanAddSignalRegion), nameof(CanUpdateSignalRegion), nameof(CanRemoveSignalRegion), nameof(CanSaveSignalRegions),
            nameof(CanComputeSignalRegions), nameof(CanExportSignalComparison), nameof(SignalRegionEditHint), nameof(SignalRegionNameError), nameof(SignalRegionPersistence),
            nameof(CanSyncSignalSpectrum), nameof(SignalSpectrumSyncHint), nameof(CanExpandSignalComparison) }) Changed(name);
    }
    private void LoadSignalRegion(SignalRegionItem item)
    {
        var options = item.Definition.Options; var rate = signalReader!.Header.ActualRateHz;
        var previous = signalDraftRestoring; signalDraftRestoring = true;
        try
        {
            signalStart = (options.StartSample / rate).ToString("G17", CultureInfo.InvariantCulture);
            signalEnd = ((options.StartSample + options.SampleCount) / rate).ToString("G17", CultureInfo.InvariantCulture);
            signalChannel = options.Channel; signalLength = options.SegmentLength.ToString(CultureInfo.InvariantCulture);
            signalWindow = SignalWindows.Single(w => w.Kind == options.Window); signalOverlap = options.OverlapPercent; signalRemoveMean = options.RemoveMean;
            RestoreSignalCalibrations(options.Calibrations); signalRegionName = item.Name; signalRegionNote = item.Note;
            foreach (var name in new[] { nameof(SignalStartSeconds), nameof(SignalEndSeconds), nameof(SelectedSignalChannel), nameof(SignalSegmentLength),
                nameof(SignalWindow), nameof(SignalOverlap), nameof(SignalRemoveMean), nameof(SignalRegionName), nameof(SignalRegionNote) }) Changed(name);
            InvalidateSignalResult(); if (item.Result is { } result) PublishSignalResult(result);
            FocusSignalRange();
        }
        finally { signalDraftRestoring = previous; }
        CaptureSignalDraft(); NotifyRegionEditing();
    }
    private void CacheSelectedRegionResult(SignalAnalysisResult result)
    {
        if (selectedSignalRegion?.Definition.Options == result.Options) { selectedSignalRegion.SetResult(result); RefreshSignalComparison(); }
    }
    private string RegionSelectionError(bool needResults)
    {
        var chosen = SignalRegions.Where(r => r.Compare).ToArray();
        if (chosen.Length is < 2 or > 4) return "请勾选 2—4 个区段。";
        if (chosen.Skip(1).Any(r => !SignalRegionComparison.SameSettings(chosen[0].Definition.Options, r.Definition.Options)))
            return "参数不一致：请统一通道、灵敏度、单位、FFT 点数、窗函数、重叠比例和去均值设置。";
        if (needResults && chosen.Any(r => r.Result is null)) return "勾选区段中有待计算项，请点击“计算勾选区段”。";
        return "";
    }
    private SignalRegionResult[] ComparedRegions() => SignalRegions.Where(r => r.Compare).Select(r => new SignalRegionResult(r.Definition, r.Result!)).ToArray();
    private void RefreshSignalComparison()
    {
        SignalComparisonPlot = null; SignalComparisonRows = [];
        SignalAnalysisResult[] inputs = [];
        SignalComparisonStatus = RegionSelectionError(true);
        if (SignalComparisonStatus.Length == 0)
        {
            var rows = ComparedRegions(); SignalRegionComparison.Validate(rows);
            inputs = rows.Select(r => r.Result).ToArray();
            SignalComparisonRows = SignalRegions.Where(r => r.Compare).ToArray();
            var options = rows[0].Result.Options; var c = options.CalibrationForChannel(); var kind = signalComparisonCurve.Kind;
            var unit = kind == 0 ? c.UnitLabel() : kind == 1 ? c.PowerUnitLabel() : c.PowerUnitLabel() + "/Hz";
            var plot = NewSignalPlot(kind == 0 ? "区段起始一段 FFT 比较" : kind == 1 ? "区段 Welch 功率谱比较" : "区段 Welch PSD 比较", "频率 (Hz)", unit);
            plot.Legends.Add(new Legend { LegendPosition = LegendPosition.TopRight });
            string[] colors = ["#2458A6", "#B66A12", "#187764", "#87459B"];
            LineStyle[] styles = [LineStyle.Solid, LineStyle.Dash, LineStyle.Dot, LineStyle.DashDot];
            for (var i = 0; i < rows.Length; i++)
            {
                var line = new ViewportLineSeries { Title = rows[i].Region.Name, Color = OxyColor.Parse(colors[i]), LineStyle = styles[i], StrokeThickness = 1.5 };
                ModalResultPlots.ConfigureTracker(line, kind == 0 ? "FFT 幅值" : kind == 1 ? "功率谱" : "功率谱密度", unit);
                line.Points.AddRange(rows[i].Result.Spectrum.Select(p => new DataPoint(p.FrequencyHz, SignalReadings.SpectrumValue(p, kind)))); plot.Series.Add(line);
            }
            SignalComparisonPlot = plot;
            SignalComparisonStatus = $"同一通道 · {c.UnitLabel()} · {options.SegmentLength} 点 · {options.Window} · 重叠 {options.OverlapPercent}% · Δf = {rows[0].Result.Header.ActualRateHz / options.SegmentLength:G7} Hz。" +
                "统计量覆盖各完整区段；PSD/功率谱平均完整分段，FFT 仅为起始一段。PSD 主峰不是模态频率。";
        }
        if (!signalComparisonInputs.SequenceEqual(inputs, ReferenceEqualityComparer.Instance))
        { signalComparisonInputs = inputs; signalComparisonIdentity = new object(); }
        signalComparisonViewport.Attach(inputs.Length == 0 ? null : signalComparisonIdentity,
            SignalComparisonPlot is { } comparison ? [comparison] : []);
        RefreshSignalBand();
        Changed(nameof(SignalComparisonPlot)); Changed(nameof(SignalComparisonRows)); Changed(nameof(SignalComparisonStatus)); NotifyRegionEditing();
    }
    public async Task ComputeSignalRegionsAsync()
    {
        if (!CanComputeSignalRegions) return;
        var chosen = SignalRegions.Where(r => r.Compare).ToArray(); var reader = signalReader!;
        using var cancel = new CancellationTokenSource(); signalCancellation = cancel; IsBusy = true; ErrorMessage = "";
        var progress = BeginSignalProgress("计算勾选区段");
        try
        {
            var results = await Task.Run(async () =>
            {
                var staged = new List<SignalAnalysisResult>(); long completed = 0; var total = chosen.Sum(r => r.Definition.Options.SampleCount);
                foreach (var item in chosen)
                {
                    cancel.Token.ThrowIfCancellationRequested();
                    var stageProgress = new RegionProgress(p => progress.Report(new("计算区段 · " + item.Name, completed + p.Completed, total, "样本")));
                    staged.Add(item.Result ?? await new SignalAnalyzer().AnalyzeAsync(reader, item.Definition.Options, cancel.Token, stageProgress));
                    completed += item.Definition.Options.SampleCount; progress.Report(new("计算区段 · " + item.Name, completed, total, "样本"));
                }
                return staged;
            });
            cancel.Token.ThrowIfCancellationRequested();
            for (var i = 0; i < chosen.Length; i++) chosen[i].SetResult(results[i]);
            RefreshSignalComparison();
            if (selectedSignalRegion?.Result is { } current && SignalParametersValid && SignalOptions() == current.Options) PublishSignalResult(current);
            StatusText = "区段比较已完成，全部结果一次提交。";
        }
        catch (OperationCanceledException) { StatusText = "已取消区段计算，此前结果保留，未提交部分结果。"; }
        catch (Exception e) when (IsSignalError(e)) { ErrorMessage = "区段计算失败：" + e.Message; }
        finally { signalCancellation = null; EndSignalProgress(); IsBusy = false; }
    }
    private sealed class RegionProgress(Action<SignalOperationProgress> report) : IProgress<SignalOperationProgress>
    { public void Report(SignalOperationProgress value) => report(value); }
}
