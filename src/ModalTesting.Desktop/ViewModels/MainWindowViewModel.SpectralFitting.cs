using System.Globalization;
using ModalTesting.Core.Models;
using OxyPlot;
using OxyPlot.Axes;
using OxyPlot.Legends;
using OxyPlot.Series;

namespace ModalTesting.Desktop.ViewModels;

public sealed partial class MainWindowViewModel
{
    private CancellationTokenSource? spectralFitCancellation;
    private string spectralFitMinimum = "100", spectralFitMaximum = "140";
    private CurveOption spectralFitCurve = new(CurveKind.Magnitude, "幅值");
    public SpectralModeFit? SpectralFit { get; private set; }
    public bool HasSpectralFit => SpectralFit is not null;
    public bool CanFitSpectra => HasSpectra && !IsBusy;
    public string SpectralFitMinimum { get => spectralFitMinimum; set { if (!IsBusy) Set(ref spectralFitMinimum, value); } }
    public string SpectralFitMaximum { get => spectralFitMaximum; set { if (!IsBusy) Set(ref spectralFitMaximum, value); } }
    public CurveOption SpectralFitCurve
    {
        get => spectralFitCurve;
        set { if (value is not null && Curves.Contains(value) && Set(ref spectralFitCurve, value)) RefreshSpectralFit(); }
    }
    public PlotModel? SpectralFitPlot { get; private set; }
    public PlotModel? SpectralFitResidualPlot { get; private set; }
    public string SpectralFitSummary => SpectralFit is not { Fit: var fit } ? "尚无敲击频响拟合结果。"
        : $"固有频率 {fit.FrequencyHz:G8} Hz · 阻尼 {fit.DampingPercent:G6}% · 复数相对误差 {fit.RelativeErrorPercent:G4}%";
    public string SpectralFitQuality => SpectralFit is not { Fit: var fit } ? ""
        : fit.NeedsReview ? "需复核：" + string.Join(" ", fit.Warnings) : "已通过当前数值检查，请结合输入曲线、残差与原始敲击复核。";
    public string SpectralFitProvenance => SpectralFit is not { } result ? ""
        : $"{result.Input.Response.Source}\n实际拟合频段 {result.Fit.MinimumFrequencyHz:G8}—{result.Fit.MaximumFrequencyHz:G8} Hz，共 {result.Fit.Samples.Count} 点；Δf = {result.Input.Spectrum.ResolutionHz:G6} Hz。\n" +
          $"窗函数：{SpectralWindows.Single(w => w.Kind == result.Input.Spectrum.Options.Window).Label}；基线：{(result.Input.Spectrum.Options.RemovePreTriggerMean ? "减去预触发段均值" : "保留原始均值")}。";
    public RelayCommand FitSpectraCommand { get; private set; } = null!;
    public RelayCommand ClearSpectralFitCommand { get; private set; } = null!;

    private void InitializeSpectralFitting()
    {
        spectralFitCurve = Curves[0];
        FitSpectraCommand = new(() => _ = FitSpectraAsync(), () => CanFitSpectra);
        ClearSpectralFitCommand = new(() => { ClearSpectralFit(); MarkProjectChanged(); }, () => !IsBusy && HasSpectralFit);
    }

    public async Task FitSpectraAsync(CancellationToken cancellationToken = default)
    {
        if (IsBusy) return;
        if (spectra is null) { ErrorMessage = "请先计算已接受敲击的 H1 频响。"; return; }
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        spectralFitCancellation = cancellation; IsBusy = true; ErrorMessage = ""; StatusText = "正在转换并拟合敲击频响…";
        try
        {
            cancellation.Token.ThrowIfCancellationRequested();
            if (!double.TryParse(spectralFitMinimum, NumberStyles.Float, CultureInfo.InvariantCulture, out var minimum) ||
                !double.TryParse(spectralFitMaximum, NumberStyles.Float, CultureInfo.InvariantCulture, out var maximum))
                throw new ArgumentException("请输入有效的起止频率（Hz，小数点用 .）。");
            var input = new SpectralFitInput(spectra, minimum, maximum);
            var fit = await fitter.FitAsync(input.Response, input.Response.MinimumFrequencyHz, input.Response.MaximumFrequencyHz, cancellation.Token, GetAnalysisDraft(MultiModeSource.ImpactSpectra, AnalysisFitKind.Single).SearchSettings);
            cancellation.Token.ThrowIfCancellationRequested();
            SpectralFit = new SpectralModeFit(input, fit); RefreshSpectralFit(); MarkProjectChanged();
            ShowAnalysisResult(MultiModeSource.ImpactSpectra, AnalysisFitKind.Single);
            StatusText = fit.NeedsReview ? "敲击拟合完成，请查看质量提示与残差。" : "敲击拟合完成，可保存频率、阻尼及完整来源。";
        }
        catch (OperationCanceledException) { StatusText = "已取消敲击拟合，已有有效结果保留。"; }
        catch (ArgumentException error)
        {
            ErrorMessage = "无法拟合敲击频响：" + error.Message;
            StatusText = HasSpectralFit ? "拟合未完成，保留原有结果及其实际频段。" : "拟合未完成，请检查频段和记录。";
        }
        finally { spectralFitCancellation = null; IsBusy = false; }
    }

    public void CancelSpectralFit() => spectralFitCancellation?.Cancel();
    private void ClearSpectralFit() { SpectralFit = null; RefreshSpectralFit(); }
    private void RestoreSpectralFit(ModalProject project)
    {
        SpectralFit = project.SpectralFit;
        // Restore the applied band, not a previous session's unsubmitted text fields.
        spectralFitMinimum = SpectralFit?.Fit.MinimumFrequencyHz.ToString("G17", CultureInfo.InvariantCulture) ?? "100";
        spectralFitMaximum = SpectralFit?.Fit.MaximumFrequencyHz.ToString("G17", CultureInfo.InvariantCulture) ?? "140";
        spectralFitCurve = Curves[0];
        Changed(nameof(SpectralFitMinimum)); Changed(nameof(SpectralFitMaximum)); Changed(nameof(SpectralFitCurve)); RefreshSpectralFit();
    }
    private void RefreshSpectralFitCommands()
    {
        Changed(nameof(CanFitSpectra)); FitSpectraCommand?.Refresh(); ClearSpectralFitCommand?.Refresh();
    }
    private void RefreshSpectralFit()
    {
        SpectralFitPlot = SpectralFit is null ? null : CreateSpectralFitPlot(SpectralFit);
        SpectralFitResidualPlot = SpectralFit is null ? null : CreateResidualPlot(SpectralFit.Fit);
        foreach (var property in new[] { nameof(SpectralFit), nameof(HasSpectralFit), nameof(SpectralFitSummary), nameof(SpectralFitQuality),
            nameof(SpectralFitProvenance), nameof(SpectralFitPlot), nameof(SpectralFitResidualPlot) }) Changed(property);
        RefreshSpectralFitCommands();
        RefreshAnalysisState();
    }
    private PlotModel CreateSpectralFitPlot(SpectralModeFit result)
    {
        var model = new PlotModel { Title = $"位移/力 · {SpectralFitCurve.Label}", TitleFontSize = 14,
            DefaultFont = "Microsoft YaHei UI", DefaultFontSize = 11, Background = OxyColors.White, Culture = CultureInfo.InvariantCulture };
        model.Legends.Add(new Legend { LegendPosition = LegendPosition.TopRight });
        model.Axes.Add(new LinearAxis { Position = AxisPosition.Bottom, Title = "频率 (Hz)",
            Minimum = result.Fit.MinimumFrequencyHz, Maximum = result.Fit.MaximumFrequencyHz });
        model.Axes.Add(new LinearAxis { Position = AxisPosition.Left,
            Title = SpectralFitCurve.Kind == CurveKind.Phase ? "相位 (°)" : "位移/力 (m/N)", StringFormat = "G4" });
        void Add(string title, IEnumerable<FrfSample> samples, OxyColor color, LineStyle style)
        {
            var line = new LineSeries { Title = title, Color = color, LineStyle = style, StrokeThickness = 1.7,
                CanTrackerInterpolatePoints = false, TrackerFormatString = "{0}\n频率: {2:0.######} Hz\n数值: {4:G8}" };
            foreach (var sample in samples)
                line.Points.Add(new DataPoint(sample.FrequencyHz, SpectralFitCurve.Kind switch
                { CurveKind.Phase => sample.PhaseDegrees, CurveKind.Real => sample.Value.Real, CurveKind.Imaginary => sample.Value.Imaginary, _ => sample.Magnitude }));
            model.Series.Add(line);
        }
        Add("H1 转换输入", result.Input.Response.Samples, OxyColor.Parse("#2469A8"), LineStyle.Solid);
        Add("局部拟合", result.Fit.Samples, OxyColor.Parse("#D97819"), LineStyle.Dash);
        return model;
    }
}
