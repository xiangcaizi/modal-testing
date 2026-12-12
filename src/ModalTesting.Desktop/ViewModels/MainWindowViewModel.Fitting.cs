using System.Globalization;
using ModalTesting.Core.Models;
using ModalTesting.Core.Units;
using ModalTesting.Numerics.ModalFitting;
using OxyPlot;
using OxyPlot.Axes;
using OxyPlot.Series;

namespace ModalTesting.Desktop.ViewModels;

public sealed partial class MainWindowViewModel
{
    private readonly IsolatedModeFitter fitter = new();
    private CancellationTokenSource? fitCancellation;
    public SingleModeFitResult? FitResult { get; private set; }
    public bool HasFit => FitResult is not null;
    public bool CanFit => HasData && !IsBusy && Data!.SourceUnit.Quantity == FrfQuantity.DisplacementPerForce;
    public IReadOnlyList<SingleModeFitResult> FitRows => FitResult is null ? Array.Empty<SingleModeFitResult>() : new[] { FitResult };
    public PlotModel? ResidualPlot { get; private set; }
    public string FitBandLabel => HasData ? $"当前频段：{appliedMinimum:G8}—{appliedMaximum:G8} Hz" : "尚无拟合频段";
    public string FitHelp => Data?.SourceUnit.Quantity is FrfQuantity.AccelerationPerForce or FrfQuantity.VelocityPerForce
        ? "当前仅支持位移/力 FRF 的拟合。"
        : "先应用包含单个共振峰的频段，再拟合。蓝色为输入，橙色虚线为拟合。";
    public string FitSummary => FitResult is null ? "尚无拟合结果。"
        : $"本软件拟合：{FitResult.FrequencyHz:G8} Hz  ·  阻尼 {FitResult.DampingPercent:G6}%  ·  复数相对误差 {FitResult.RelativeErrorPercent:G4}%";
    public string FitQuality => FitResult is null ? "" : FitResult.NeedsReview
        ? "需复核：" + string.Join(" ", FitResult.Warnings)
        : "已通过当前数值检查，请结合曲线和残差复核。";
    public string FitProvenance => FitResult is null ? ""
        : $"来源：{FitResult.Input.Source}\n拟合频段：{FitResult.MinimumFrequencyHz:G8}—{FitResult.MaximumFrequencyHz:G8} Hz，共 {FitResult.Samples.Count} 点；算法：{SingleModeFitResult.Algorithm}";
    public string FitBackground => FitResult is null ? "" : $"局部背景（m/N）：实部 {FitResult.Background.Real:G8}，虚部 {FitResult.Background.Imaginary:G8}。去均值相对误差：{100 * FitResult.VariationError:G4}%。";
    public RelayCommand FitCommand { get; private set; } = null!;
    public RelayCommand ClearFitCommand { get; private set; } = null!;

    public Task FitCurrentRangeAsync(CancellationToken cancellationToken = default) => FitImportedBandAsync(appliedMinimum, appliedMaximum, cancellationToken);

    private async Task FitImportedBandAsync(double minimum, double maximum, CancellationToken cancellationToken)
    {
        if (IsBusy) return;
        if (Data is null) { ErrorMessage = "请先导入位移/力 FRF。"; return; }
        var input = Data;
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        fitCancellation = cancellation;
        IsBusy = true;
        ErrorMessage = "";
        StatusText = "正在拟合当前频段…";
        try
        {
            var result = await fitter.FitAsync(input, minimum, maximum, cancellation.Token, GetAnalysisDraft(MultiModeSource.ImportedFrf, AnalysisFitKind.Single).SearchSettings);
            cancellation.Token.ThrowIfCancellationRequested();
            FitResult = result;
            RefreshFitState();
            RebuildPlot();
            MarkProjectChanged();
            ShowAnalysisResult(MultiModeSource.ImportedFrf, AnalysisFitKind.Single);
            StatusText = result.NeedsReview ? "拟合完成，存在需要复核的质量提示。" : "拟合完成，可查看参数、叠加曲线和残差。";
        }
        catch (OperationCanceledException) { StatusText = "已取消拟合，原有结果保持不变。"; }
        catch (ArgumentException error)
        {
            ErrorMessage = "无法拟合：" + error.Message;
            StatusText = HasFit ? "拟合失败，保留原有结果及其频段。" : "拟合失败，尚无拟合结果。";
        }
        finally { fitCancellation = null; IsBusy = false; }
    }

    public void CancelFit() => fitCancellation?.Cancel();

    private void ClearFit()
    {
        var changed = FitResult is not null;
        FitResult = null;
        RefreshFitState();
        if (HasData) RebuildPlot();
        if (changed) MarkProjectChanged();
    }

    private void RefreshFitState()
    {
        ResidualPlot = FitResult is null ? null : CreateResidualPlot(FitResult);
        foreach (var name in new[] { nameof(FitResult), nameof(HasFit), nameof(FitRows), nameof(FitSummary), nameof(FitQuality),
            nameof(FitProvenance), nameof(FitBackground), nameof(ResidualPlot), nameof(FitHelp), nameof(CanFit) }) Changed(name);
        RefreshCommands();
        RefreshAnalysisState();
    }

    private static PlotModel CreateResidualPlot(SingleModeFitResult fit)
    {
        var model = new PlotModel { Title = "复数残差的幅值", TitleFontSize = 16, DefaultFont = "Microsoft YaHei UI",
            Culture = CultureInfo.InvariantCulture, Background = OxyColors.White };
        model.Axes.Add(new LinearAxis { Position = AxisPosition.Bottom, Title = "频率 (Hz)",
            Minimum = fit.Samples[0].FrequencyHz, Maximum = fit.Samples[^1].FrequencyHz });
        model.Axes.Add(new LinearAxis { Position = AxisPosition.Left, Title = "|输入 − 拟合| (m/N)", Minimum = 0, StringFormat = "G4" });
        var series = new LineSeries { Color = OxyColor.Parse("#9A4B08"), CanTrackerInterpolatePoints = false,
            TrackerFormatString = "频率: {2:0.######} Hz\n残差幅值: {4:G8} m/N" };
        foreach (var sample in fit.ResidualSamples) series.Points.Add(new DataPoint(sample.FrequencyHz, sample.Magnitude));
        model.Series.Add(series);
        return model;
    }
}
