using System.Globalization;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Models;
using ModalTesting.Numerics.Spectra;
using OxyPlot;
using OxyPlot.Axes;
using OxyPlot.Series;

namespace ModalTesting.Desktop.ViewModels;

public sealed record WindowOption(SpectralWindow Kind, string Label);

public sealed partial class MainWindowViewModel
{
    private SpectralOptions spectralOptions = SpectralOptions.Default;
    private SpectralAnalysis? spectra;
    private CancellationTokenSource? spectraCancellation;
    private CurveOption spectralCurve = new(CurveKind.Magnitude, "幅值");
    private PlotModel? h1Plot, coherencePlot;
    private readonly FrequencyPlotViewport spectralFrequencyViewport = new();
    public IReadOnlyList<WindowOption> SpectralWindows { get; } = Array.AsReadOnly(new[] {
        new WindowOption(SpectralWindow.Rectangular, "矩形窗（敲击默认）"), new WindowOption(SpectralWindow.PeriodicHann, "Hann 窗（比较用）") });
    public WindowOption SelectedSpectralWindow
    {
        get => SpectralWindows.Single(w => w.Kind == spectralOptions.Window);
        set
        {
            if (IsBusy || value is null || !SpectralWindows.Contains(value) || value.Kind == spectralOptions.Window) return;
            spectralOptions = new(value.Kind, spectralOptions.RemovePreTriggerMean); Changed();
            InvalidateSpectra(); MarkProjectChanged();
        }
    }
    public bool RemovePreTriggerMean
    {
        get => spectralOptions.RemovePreTriggerMean;
        set
        {
            if (IsBusy || value == spectralOptions.RemovePreTriggerMean) return;
            spectralOptions = new(spectralOptions.Window, value); Changed(); InvalidateSpectra(); MarkProjectChanged();
        }
    }
    public SpectralAnalysis? Spectra => spectra;
    public bool HasSpectra => spectra is not null;
    public IReadOnlyList<SpectralBin> SpectralRows => spectra?.Bins ?? Array.Empty<SpectralBin>();
    public string SpectralInputSummary => $"已接受 {impacts.Count(e => e.Decision == ImpactDecision.Accepted)} 条；仅使用已接受记录。改变接受状态或处理设置后，请重新计算。";
    public string SpectralSummary => spectra is null ? "尚无当前结果，请复核敲击记录并计算。"
        : $"{spectra.AverageCount} 次谱平均 · Δf = {spectra.ResolutionHz:G6} Hz · {spectra.Bins.Count} 个频点 · 有效 H1 {spectra.Bins.Count(b => b.H1 is not null)} 点\n" +
          $"{spectra.Settings.Force.Point} {spectra.Settings.Force.Direction} → {spectra.Settings.Response.Point} {spectra.Settings.Response.Direction}；加速度/力 (m/s²/N)。";
    public string SpectralWarnings => spectra is null ? "矩形窗需覆盖完整力脉冲与衰减响应；请先检查原始波形。" : string.Join("\n", spectra.Warnings);
    public PlotModel? H1Plot { get => h1Plot; private set => Set(ref h1Plot, value); }
    public PlotModel? CoherencePlot { get => coherencePlot; private set => Set(ref coherencePlot, value); }
    public CurveOption SpectralCurve
    {
        get => spectralCurve;
        set { if (value is not null && Curves.Contains(value) && Set(ref spectralCurve, value)) RebuildSpectralPlots(); }
    }
    public RelayCommand ComputeSpectraCommand { get; private set; } = null!;
    public RelayCommand ResetSpectralZoomCommand { get; private set; } = null!;
    private void InitializeSpectra()
    {
        InitializeSpectralFitting();
        spectralCurve = Curves[0];
        ComputeSpectraCommand = new(() => _ = ComputeSpectraAsync(), () => !IsBusy && impacts.Any(e => e.Decision == ImpactDecision.Accepted));
        ResetSpectralZoomCommand = new(spectralFrequencyViewport.Reset, () => !IsBusy && HasSpectra);
    }
    public async Task ComputeSpectraAsync(CancellationToken cancellationToken = default)
    {
        if (IsBusy) return;
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        spectraCancellation = cancellation; IsBusy = true; ErrorMessage = ""; StatusText = "正在计算平均谱、H1 频响与相干…";
        try
        {
            var session = new AcquisitionSession(acquisitionSettings, impacts); var options = spectralOptions;
            var result = await Task.Run(() => new ImpactSpectrumAnalyzer().Analyze(session, options, cancellation.Token), cancellation.Token);
            cancellation.Token.ThrowIfCancellationRequested();
            ClearSpectralFit(); InvalidateMultiMode(MultiModeSource.ImpactSpectra); spectra = result; RefreshSpectra(); MarkProjectChanged(); SelectedTab = 4;
            StatusText = $"已完成 {result.AverageCount} 次谱平均；H1 单位为加速度/力。";
        }
        catch (OperationCanceledException) { StatusText = "已取消频谱计算；当前记录和已有有效结果保留。"; }
        catch (ArgumentException error) { ErrorMessage = "无法计算频谱：" + error.Message; StatusText = "计算未完成，请检查已接受记录。"; }
        finally { spectraCancellation = null; IsBusy = false; }
    }
    public void CancelSpectra() => spectraCancellation?.Cancel();
    private void InvalidateSpectra()
    {
        ClearSpectralFit(); InvalidateMultiMode(MultiModeSource.ImpactSpectra); spectra = null; RefreshSpectra();
    }
    private void RefreshSpectralInputs()
    {
        if (spectra is not null && !spectra.Matches(new AcquisitionSession(acquisitionSettings, impacts))) InvalidateSpectra();
        Changed(nameof(SpectralInputSummary)); RefreshSpectralCommands();
    }
    private void RestoreSpectra(ModalProject project)
    {
        spectralOptions = project.SpectralOptions; spectra = project.Spectra; spectralCurve = Curves[0];
        RestoreSpectralFit(project);
        Changed(nameof(SelectedSpectralWindow)); Changed(nameof(RemovePreTriggerMean)); Changed(nameof(SpectralCurve)); RefreshSpectra();
    }
    private void RefreshSpectra()
    {
        foreach (var property in new[] { nameof(Spectra), nameof(HasSpectra), nameof(SpectralRows), nameof(SpectralSummary), nameof(SpectralWarnings) }) Changed(property);
        RebuildSpectralPlots(); RefreshSpectralCommands();
        RefreshMultiCommands();
        RefreshAnalysisInput(); RefreshAnalysisState();
    }
    private void RefreshSpectralCommands() { ComputeSpectraCommand?.Refresh(); ResetSpectralZoomCommand?.Refresh(); RefreshSpectralFitCommands(); }
    private void RebuildSpectralPlots()
    {
        if (spectra is null) { spectralFrequencyViewport.Attach(null, []); H1Plot = null; CoherencePlot = null; return; }
        H1Plot = SpectralPlot($"H1 · {SpectralCurve.Label}", SpectralCurve.Kind == CurveKind.Phase ? "相位 (°)" : "加速度/力 (m/s²/N)",
            b => SpectralCurve.Kind switch { CurveKind.Phase => b.PhaseDegrees, CurveKind.Real => b.Real, CurveKind.Imaginary => b.Imaginary, _ => b.Magnitude }, false);
        CoherencePlot = SpectralPlot(spectra.AverageCount == 1 ? "相干 · 至少需要两次独立敲击" : "相干 · γ²", "相干 (0–1)", b => b.Coherence, true);
        spectralFrequencyViewport.Attach(spectra, [H1Plot, CoherencePlot]);
    }
    private PlotModel SpectralPlot(string title, string unit, Func<SpectralBin, double?> ordinate, bool coherence)
    {
        var model = new PlotModel { Title = title, TitleFontSize = 14, DefaultFont = "Microsoft YaHei UI", DefaultFontSize = 11,
            Culture = CultureInfo.InvariantCulture, Background = OxyColors.White,
            TextColor = OxyColor.Parse("#526278"), TitleColor = OxyColor.Parse("#172B42"), PlotAreaBorderColor = OxyColor.Parse("#DCE3EC") };
        model.Axes.Add(new LinearAxis { Position = AxisPosition.Bottom, Title = "频率 (Hz)", Minimum = 0, Maximum = spectra!.Bins[^1].FrequencyHz,
            MajorGridlineStyle = LineStyle.Solid, MajorGridlineColor = OxyColor.Parse("#EDF0F5") });
        // Keep exact 0/1 curves inside the plot instead of underneath its frame.
        model.Axes.Add(new LinearAxis { Position = AxisPosition.Left, Title = unit, ClipTitle = false, Minimum = coherence ? -.05 : double.NaN,
            Maximum = coherence ? 1.05 : double.NaN, AbsoluteMinimum = coherence ? -.05 : double.MinValue, AbsoluteMaximum = coherence ? 1.05 : double.MaxValue,
            StringFormat = "G4", MajorGridlineStyle = LineStyle.Solid, MajorGridlineColor = OxyColor.Parse("#EDF0F5") });
        var series = new LineSeries { Color = OxyColor.Parse(coherence ? "#247B69" : "#2458A6"), StrokeThickness = 1.5,
            CanTrackerInterpolatePoints = false, TrackerFormatString = "频率: {2:0.######} Hz\n数值: {4:G8}" };
        // NaN is a plot gap only; missing values remain null in the domain model and project.
        foreach (var bin in spectra.Bins) series.Points.Add(new DataPoint(bin.FrequencyHz, ordinate(bin) ?? double.NaN));
        model.Series.Add(series); return model;
    }
}
