using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using ModalTesting.Core.Models;
using ModalTesting.Core.Signals;
using OxyPlot;
using OxyPlot.Axes;
using OxyPlot.Series;

namespace ModalTesting.Desktop.ViewModels;

public sealed class TransferChannelChoice(int index, string label, bool selected, Action changed) : INotifyPropertyChanged
{
    private bool included = selected;
    public int Index { get; } = index;
    public string Label { get; } = label;
    public bool Included { get => included; set { if (included == value) return; included = value; PropertyChanged?.Invoke(this, new(nameof(Included))); changed(); } }
    public event PropertyChangedEventHandler? PropertyChanged;
}

public sealed partial class SignalTransferEditorModel : INotifyPropertyChanged
{
    private int referenceIndex, resultIndex, curve;
    private string minimum = "", maximum = "", message = "";
    private bool busy;
    public SignalTransferEditorModel(MainWindowViewModel owner, SignalHeader header, SignalAnalysisOptions options, bool saved = false, int? savedResponse = null)
    {
        Owner = owner; Header = header; Options = options; IsSaved = saved;
        References = Enumerable.Range(0, header.Channels.Count).Where(i => options.Calibrations!.ForChannel(i).Kind == SignalSensorKind.Force)
            .Select(i => new SignalChannelChoice(i, Label(i))).ToArray();
        referenceIndex = saved ? options.Channel : References.FirstOrDefault(c => Setup(c.Index)?.Role == SignalChannelRole.Reference)?.Index ?? References.FirstOrDefault()?.Index ?? -1;
        var indices = Enumerable.Range(0, header.Channels.Count).Where(i => options.Calibrations!.ForChannel(i).Kind == SignalSensorKind.Acceleration).ToArray();
        var hasRoles = indices.Any(i => Setup(i)?.Role == SignalChannelRole.Response);
        Responses = indices.Select(i => new TransferChannelChoice(i, Label(i), saved ? i == savedResponse : !hasRoles || Setup(i)?.Role == SignalChannelRole.Response, Clear)).ToArray();
        if (References.Count == 0 || Responses.Count == 0) message = "先在后处理的“传感器灵敏度换算”中设置至少一个力通道和一个加速度通道，再重新准备频响分析。";
    }
    private SignalChannelSetup? Setup(int i) => Header.Configuration?.ForPhysicalChannel(Header.Channels[i].PhysicalChannel);
    private string Label(int i) => MainWindowViewModel.SignalChannelLabel(Header, i);
    public MainWindowViewModel Owner { get; }
    public SignalHeader Header { get; }
    public SignalAnalysisOptions Options { get; }
    public bool IsSaved { get; }
    public bool CanEdit => !Busy && !IsSaved && !Owner.IsBusy;
    public bool Busy { get => busy; set { busy = value; Notify(); Refresh(); } }
    public int ReferenceIndex { get => referenceIndex; set { if (!CanEdit || referenceIndex == value || !References.Any(c => c.Index == value)) return; referenceIndex = value; Notify(); Clear(); } }
    public IReadOnlyList<SignalChannelChoice> References { get; }
    public IReadOnlyList<TransferChannelChoice> Responses { get; }
    public IReadOnlyList<SignalTransferSpectrum> Results { get; private set; } = [];
    public IReadOnlyList<SignalChannelChoice> ResultChannels => Results.Select((r, i) => new SignalChannelChoice(i, MainWindowViewModel.SignalChannelLabel(r.Source.Header, r.Source.ResponseChannel))).ToArray();
    public int ResultIndex { get => resultIndex; set { if (value < 0 || value >= Results.Count || value == resultIndex) return; resultIndex = value; Notify(); Draw(); } }
    public SignalTransferSpectrum? SelectedResult => Results.ElementAtOrDefault(resultIndex);
    public IReadOnlyList<string> Curves { get; } = ["幅值", "相位", "实部", "虚部"];
    public int Curve { get => curve; set { if (value is < 0 or > 3 || value == curve) return; curve = value; Notify(); Draw(); } }
    public string MinimumHz { get => minimum; set { if (!CanEdit || value == minimum) return; minimum = value; SetBandSelectionError(""); Notify(); Refresh(); UpdateBandVisuals(); } }
    public string MaximumHz { get => maximum; set { if (!CanEdit || value == maximum) return; maximum = value; SetBandSelectionError(""); Notify(); Refresh(); UpdateBandVisuals(); } }
    public string Message { get => message; set { message = value; HasOperationNotice = false; Notify(); Notify(nameof(HasOperationNotice)); } }
    public bool HasOperationNotice { get; private set; }
    public void ReportOperationNotice(string text) { Message = text; HasOperationNotice = true; Notify(nameof(HasOperationNotice)); }
    public bool CanCompute => CanEdit && Owner.CanUseFrequencyDraft(this) && ReferenceIndex >= 0 && Responses.Any(r => r.Included) && (!IsImpact || (ImpactError.Length == 0 && ImpactReview?.AcceptedCount > 0));
    public bool HasResults => Results.Count > 0;
    public bool CanAdd => CanEdit && Owner.CanUseFrequencyDraft(this) && HasResults && BandError.Length == 0 && !IsAddedToProject;
    public string BandError
    {
        get { if (!HasResults) return "计算后选择要保存的共同有效正频率范围。"; try { _ = Inputs(); return ""; } catch (Exception e) when (e is ArgumentException or FormatException or OverflowException) { return e.Message; } }
    }
    public SignalTransferInput[] Inputs()
    {
        var low = ModalScanInput.Number(MinimumHz, "频段下限 (Hz)"); var high = ModalScanInput.Number(MaximumHz, "频段上限 (Hz)");
        return Results.Select(r =>
        {
            try { return new SignalTransferInput(r, low, high); }
            catch (ArgumentException e) { throw new ArgumentException(r.Source.Header.Channels[r.Source.ResponseChannel].Name + "：" + e.Message); }
        }).ToArray();
    }
    public string InputSummary => $"{(Header.Origin == SignalOrigin.Simulation ? "模拟记录" : "实测记录")} · [{Options.StartSample / Header.ActualRateHz:G6}, {(Options.StartSample + Options.SampleCount) / Header.ActualRateHz:G6}) s · {Options.SegmentLength} 点/段 · " + (IsImpact ? "敲击分段 · 矩形窗 · 预触发去均值\n" : $"{(Options.Window == SignalWindow.Hann ? "Hann 窗" : "矩形窗")} · 重叠 {Options.OverlapPercent}% · {(Options.RemoveMean ? "逐段去均值" : "保留均值")}\n") +
        "使用准备分析时的选段及各通道换算；参考统一为 N，响应统一为 m/s²。";
    public string ResultSummary => SelectedResult is not { } r ? "选择参考与响应后计算 H1。" :
        $"{r.Source.DescribeAverages()} · Δf = {Header.ActualRateHz / Options.SegmentLength:G6} Hz · 有效 {r.Bins.Count(b => b.H1 is not null)}/{r.Bins.Count} 点" + (r.Source.Impacts is null ? $" · 尾部 {r.Source.UnusedTailSamples} 点未参与谱平均\n" : "\n") + r.Quality.Summary + "\n" + string.Join("\n", r.Warnings);
    public PlotModel? H1Plot { get; private set; }
    public PlotModel? CoherencePlot { get; private set; }
    public string H1Notice => SelectedResult is not { } r ? "" : r.Bins.All(b => b.H1 is null)
        ? "H1 不可用：力谱未达到计算下限。请核对参考通道、灵敏度和所选记录是否包含有效激励。"
        : Curve == 1 && r.Bins.All(b => b.PhaseDegrees is null)
        ? "相位不可用：H1 幅值为零或缺失。可切换到幅值、力谱和响应谱检查。" : "";
    public string ForceSpectrumNotice => SelectedResult is { } r && r.Bins.All(b => b.Density.Force == 0)
        ? "力谱全部为零，对数轴无法显示零值。请核对参考通道及分析区段；零值仍保留在结果中。" : "";
    public string ResponseSpectrumNotice => SelectedResult is { } r && r.Bins.All(b => b.Density.Response == 0)
        ? "响应谱全部为零，对数轴无法显示零值。请核对响应通道及分析区段；零值仍保留在结果中。" : "";
    public string CoherenceNotice => SelectedResult is not { } r ? "" : r.Source.AverageCount == 1
        ? r.Source.SingleAverageAdvice()
        : r.Bins.All(b => b.Coherence is null) ? "相干不可用：当前响应没有同时满足力谱下限和响应功率条件的频点，请检查力谱与响应谱。" : "";
    public void Publish(IReadOnlyList<SignalTransferSpectrum> results, double? low = null, double? high = null)
    {
        Results = results; resultIndex = 0; SetBandSelectionError("");
        // Offer the longest common usable band; adding it remains an explicit action.
        var bestStart = 1; var bestCount = 0; var start = 1; var count = 0;
        for (var k = 1; k < results[0].Bins.Count; k++)
        { if (results.All(r => r.Bins[k].H1 is not null)) { if (count == 0) start = k; count++; } else count = 0; if (count > bestCount) { bestStart = start; bestCount = count; } }
        minimum = (low ?? (bestCount > 0 ? results[0].Bins[bestStart].FrequencyHz : Header.ActualRateHz / Options.SegmentLength)).ToString("G17", CultureInfo.InvariantCulture);
        maximum = (high ?? (bestCount > 0 ? results[0].Bins[bestStart + bestCount - 1].FrequencyHz : Header.ActualRateHz / 2)).ToString("G17", CultureInfo.InvariantCulture);
        foreach (var p in new[] { nameof(Results), nameof(ResultChannels), nameof(ResultIndex), nameof(MinimumHz), nameof(MaximumHz) }) Notify(p);
        Message = IsSaved ? "频响项的只读来源快照；保存状态见上方。" : "计算完成。可加入工程生成频响项，按 Ctrl+S 保存草稿及来源。"; Draw(); Refresh();
    }
    private void Clear() { ClearImpacts(); ClearResults("设置已更改，请重新识别敲击或计算 H1。"); }
    private void ClearResults(string text) { Results = []; H1Plot = CoherencePlot = ForceSpectrumPlot = ResponseSpectrumPlot = null; SetBandSelectionError(""); Message = text; Notify(nameof(ResultChannels)); Draw(); Refresh(); TouchDraft(); }
    private void Refresh() { foreach (var p in new[] { nameof(CanEdit), nameof(CanCompute), nameof(HasResults), nameof(CanAdd), nameof(CanSelectBand), nameof(BandError) }) Notify(p); RefreshImpacts(); Owner.RefreshFrequencyNavigation(); }
    private void Draw()
    {
        H1Plot = CoherencePlot = ForceSpectrumPlot = ResponseSpectrumPlot = null;
        if (SelectedResult is { } result)
        {
            H1Plot = Plot("H1 · " + Curves[Math.Clamp(Curve, 0, 3)], Curve == 1 ? "相位 (°)" : "加速度/力 (m/s²/N)");
            CoherencePlot = Plot("相干", "γ²"); CoherencePlot.Axes[1].Minimum = -.05; CoherencePlot.Axes[1].Maximum = 1.05;
            var h = new ViewportLineSeries { Color = OxyColor.Parse("#2458A6"), StrokeThickness = 1.5 }; var c = new ViewportLineSeries { Color = OxyColor.Parse("#28755B"), StrokeThickness = 1.5 };
            ModalResultPlots.ConfigureTracker(h, Curves[Math.Clamp(Curve, 0, 3)], "m/s²/N");
            ModalResultPlots.ConfigureTracker(c, "相干", "无量纲");
            foreach (var b in result.Bins)
            { h.Points.Add(new(b.FrequencyHz, (Curve switch { 1 => b.PhaseDegrees, 2 => b.Real, 3 => b.Imaginary, _ => b.Magnitude }) ?? double.NaN)); c.Points.Add(new(b.FrequencyHz, b.Coherence ?? double.NaN)); }
            H1Plot.Series.Add(h); CoherencePlot.Series.Add(c);
            ForceSpectrumPlot = Plot("力自功率谱密度", "PSD (N²/Hz)");
            ResponseSpectrumPlot = Plot("响应自功率谱密度", "PSD ((m/s²)²/Hz)");
            foreach (var plot in new[] { ForceSpectrumPlot, ResponseSpectrumPlot })
            { var title=plot.Axes[1].Title; plot.Axes.RemoveAt(1); plot.Axes.Add(new LogarithmicAxis { Position=AxisPosition.Left,Title=title,ClipTitle=false,StringFormat="G3" }); }
            var force = new ViewportLineSeries { Color=OxyColor.Parse("#B76816"), StrokeThickness=1.5 };
            var response = new ViewportLineSeries { Color=OxyColor.Parse("#2458A6"), StrokeThickness=1.5 };
            ModalResultPlots.ConfigureTracker(force, "力 PSD", "N²/Hz");
            ModalResultPlots.ConfigureTracker(response, "响应 PSD", "(m/s²)²/Hz");
            foreach(var b in result.Bins) { force.Points.Add(new(b.FrequencyHz,b.Density.Force>0?b.Density.Force:double.NaN)); response.Points.Add(new(b.FrequencyHz,b.Density.Response>0?b.Density.Response:double.NaN)); }
            ForceSpectrumPlot.Series.Add(force); ResponseSpectrumPlot.Series.Add(response);
            var floor=result.Bins.Max(b=>b.Density.Force)*SignalTransferSpectrum.RelativeForceFloor;
            if(floor>0) ForceSpectrumPlot.Annotations.Add(new OxyPlot.Annotations.LineAnnotation { Type=OxyPlot.Annotations.LineAnnotationType.Horizontal,Y=floor,Color=OxyColors.DarkRed,LineStyle=LineStyle.Dash,Text="H1 计算下限",TextVerticalAlignment=VerticalAlignment.Bottom });
            // All four charts describe the same sampled domain, including missing bins and zero PSD.
            foreach (var plot in FrequencyPlots)
            {
                plot.Axes[0].Minimum = result.Bins[0].FrequencyHz;
                plot.Axes[0].Maximum = result.Bins[^1].FrequencyHz;
                plot.Axes[0].MinimumPadding = plot.Axes[0].MaximumPadding = 0;
            }
        }
        LinkFrequencyAxes();
        Notify(nameof(H1Plot)); Notify(nameof(CoherencePlot)); Notify(nameof(CoherenceNotice)); Notify(nameof(H1Notice)); Notify(nameof(ForceSpectrumNotice)); Notify(nameof(ResponseSpectrumNotice)); Notify(nameof(ForceSpectrumPlot)); Notify(nameof(ResponseSpectrumPlot)); Notify(nameof(ResultSummary)); UpdateBandVisuals();
    }
    private static PlotModel Plot(string title, string y)
    {
        var plot = new PlotModel { Title = title, TitleFontSize = 13, DefaultFont = "Microsoft YaHei UI", DefaultFontSize = 11, Background = OxyColors.White };
        plot.Axes.Add(new ModalPlotAxis { Position = AxisPosition.Bottom, Title = "频率 (Hz)" });
        plot.Axes.Add(new ModalPlotAxis { Position = AxisPosition.Left, Title = y, ClipTitle = false, StringFormat = "G4" }); return plot;
    }
    public event PropertyChangedEventHandler? PropertyChanged;
    private void Notify([CallerMemberName] string? name = null)
    {
        PropertyChanged?.Invoke(this, new(name));
        if (name is nameof(MinimumHz) or nameof(MaximumHz) or nameof(Curve) or nameof(ResultIndex) or nameof(ImpactIndex) or nameof(ImpactResponseIndex) or nameof(RejectReason)) TouchDraft();
    }
}
