using System.Globalization;
using ModalTesting.Core.Models;
using ModalTesting.Core.Units;
using ModalTesting.Numerics.ModalFitting;
using OxyPlot;
using OxyPlot.Axes;
using OxyPlot.Legends;
using OxyPlot.Series;

namespace ModalTesting.Desktop.ViewModels;

public sealed record MultiSourceOption(MultiModeSource Kind, string Label);
public sealed record JointModeRow(int Number, FittedMode Mode);

public sealed partial class MainWindowViewModel
{
    private CancellationTokenSource? multiModeCancellation;
    private string multiMinimum = "350", multiMaximum = "650", multiSeeds = "480, 520";
    private MultiSourceOption multiSource = new(MultiModeSource.ImportedFrf, "导入的位移/力 FRF");
    private CurveOption multiCurve = new(CurveKind.Magnitude, "幅值");
    public IReadOnlyList<MultiSourceOption> MultiSources { get; } = Array.AsReadOnly(new[] {
        new MultiSourceOption(MultiModeSource.ImportedFrf, "导入的位移/力 FRF"), new MultiSourceOption(MultiModeSource.ImpactSpectra, "已计算的敲击 H1") });
    public MultiSourceOption MultiSource
    {
        get => multiSource;
        set { if (!IsBusy && value is not null && MultiSources.Contains(value) && Set(ref multiSource, value)) RefreshMultiCommands(); }
    }
    public string MultiMinimum { get => multiMinimum; set { if (!IsBusy) Set(ref multiMinimum, value); } }
    public string MultiMaximum { get => multiMaximum; set { if (!IsBusy) Set(ref multiMaximum, value); } }
    public string MultiSeeds { get => multiSeeds; set { if (!IsBusy) Set(ref multiSeeds, value); } }
    public CurveOption MultiCurve
    {
        get => multiCurve;
        set { if (value is not null && Curves.Contains(value) && Set(ref multiCurve, value)) RefreshMultiMode(); }
    }
    public MultiModeAnalysis? MultiMode { get; private set; }
    public bool HasMultiMode => MultiMode is not null;
    public bool CanFitMultiMode => !IsBusy && (MultiSource.Kind == MultiModeSource.ImpactSpectra ? HasSpectra : Data?.SourceUnit.Quantity == FrfQuantity.DisplacementPerForce);
    public string MultiInputSummary => MultiSource.Kind == MultiModeSource.ImpactSpectra ? HasSpectra
        ? $"当前可用：{spectra!.AverageCount} 次敲击平均；选区将转换为位移/力。" : "请先接受敲击并在“频响与相干”计算 H1。"
        : Data is null ? "请先导入 FRF；可使用 overlapping-modes.frf 双模态样例。" : $"当前输入：{Data.Source}；单位 {Data.SourceUnit.SiSymbol}。";
    public string MultiSummary => MultiMode is null ? "尚无联合拟合结果。"
        : $"{MultiMode.Fit.Modes.Count} 阶联合拟合 · 复数相对误差 {MultiMode.Fit.RelativeErrorPercent:G5}% · 去均值相对误差 {100 * MultiMode.Fit.VariationError:G5}%";
    public string MultiProvenance => MultiMode is not { } result ? "" :
        $"当前结果来源：{(result.Source == MultiModeSource.ImportedFrf ? "导入 FRF" : "敲击 H1 转换")} · {result.Fit.Input.Source}\n" +
        $"结果频段 {result.Fit.MinimumFrequencyHz:G8}—{result.Fit.MaximumFrequencyHz:G8} Hz，{result.Fit.Samples.Count} 点；使用初值 {string.Join(", ", result.Fit.InitialFrequencies.Select(f => f.ToString("G8", CultureInfo.InvariantCulture)))} Hz。";
    public string MultiQuality => MultiMode is null ? "" : string.Join("\n", MultiMode.Fit.Warnings.Concat(MultiMode.SpectralInput?.Spectrum.Warnings ?? Array.Empty<string>())) is { Length: > 0 } text
        ? "需复核：" + text : "已通过当前数值检查；请改变初值和频段复核稳定性。低残差不能证明模态数正确。";
    public IReadOnlyList<JointModeRow> MultiRows => MultiMode is null ? Array.Empty<JointModeRow>() : MultiMode.Fit.Modes.Select((m, i) => new JointModeRow(i + 1, m)).ToArray();
    public PlotModel? MultiPlot { get; private set; }
    public PlotModel? MultiResidualPlot { get; private set; }
    public RelayCommand FitMultiModeCommand { get; private set; } = null!;
    public RelayCommand ClearMultiModeCommand { get; private set; } = null!;
    private void InitializeMultiMode()
    {
        multiSource = MultiSources[0]; multiCurve = Curves[0];
        FitMultiModeCommand = new(() => _ = FitMultiModeAsync(), () => CanFitMultiMode);
        ClearMultiModeCommand = new(() => { MultiMode = null; RefreshMultiMode(); MarkProjectChanged(); }, () => !IsBusy && HasMultiMode);
    }
    public async Task FitMultiModeAsync(CancellationToken cancellationToken = default)
    {
        if (IsBusy) return;
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        multiModeCancellation = cancellation; IsBusy = true; ErrorMessage = ""; StatusText = "正在联合拟合多个模态…";
        try
        {
            cancellation.Token.ThrowIfCancellationRequested();
            if (!double.TryParse(multiMinimum, NumberStyles.Float, CultureInfo.InvariantCulture, out var low) ||
                !double.TryParse(multiMaximum, NumberStyles.Float, CultureInfo.InvariantCulture, out var high)) throw new ArgumentException("请输入有效的起止频率。");
            var parts = multiSeeds.Split(new[] { ',', '，', ';', '；', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length is < 2 or > 4) throw new ArgumentException("请输入 2—4 个递增的初始频率，用逗号分隔。");
            var seeds = new double[parts.Length];
            for (var i = 0; i < parts.Length; i++)
                if (!double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out seeds[i])) throw new ArgumentException("初始频率必须为数值，小数点用 .。");
            SpectralFitInput? derived = null;
            FrequencyResponse input;
            if (MultiSource.Kind == MultiModeSource.ImpactSpectra)
            {
                derived = new SpectralFitInput(spectra ?? throw new ArgumentException("请先计算敲击 H1。"), low, high);
                input = derived.Response; low = input.MinimumFrequencyHz; high = input.MaximumFrequencyHz;
            }
            else input = Data ?? throw new ArgumentException("请先导入位移/力 FRF。");
            var fit = await new JointModeFitter().FitAsync(input, low, high, seeds, cancellation.Token);
            cancellation.Token.ThrowIfCancellationRequested();
            MultiMode = new(fit, derived); RefreshMultiMode(); MarkProjectChanged(); SelectedTab = 6;
            StatusText = "联合拟合完成，请复核各阶参数、重构曲线与残差。";
        }
        catch (OperationCanceledException) { StatusText = "已取消联合拟合，已有有效结果保留。"; }
        catch (ArgumentException error) { ErrorMessage = "无法联合拟合：" + error.Message; StatusText = "拟合未完成，已有有效结果保留。"; }
        finally { multiModeCancellation = null; IsBusy = false; }
    }
    public void CancelMultiMode() => multiModeCancellation?.Cancel();
    private void InvalidateMultiMode(MultiModeSource source)
    {
        if (MultiMode?.Source == source) { MultiMode = null; RefreshMultiMode(); }
        RefreshMultiCommands();
    }
    private void RestoreMultiMode(ModalProject project)
    {
        MultiMode = project.MultiMode; multiSource = MultiSources.Single(s => s.Kind == (MultiMode?.Source ?? MultiModeSource.ImportedFrf));
        multiMinimum = MultiMode?.Fit.MinimumFrequencyHz.ToString("G17", CultureInfo.InvariantCulture) ?? "350";
        multiMaximum = MultiMode?.Fit.MaximumFrequencyHz.ToString("G17", CultureInfo.InvariantCulture) ?? "650";
        multiSeeds = MultiMode is null ? "480, 520" : string.Join(", ", MultiMode.Fit.InitialFrequencies.Select(f => f.ToString("G17", CultureInfo.InvariantCulture)));
        multiCurve = Curves[0];
        foreach (var name in new[] { nameof(MultiSource), nameof(MultiMinimum), nameof(MultiMaximum), nameof(MultiSeeds), nameof(MultiCurve) }) Changed(name);
        RefreshMultiMode();
    }
    private void RefreshMultiCommands()
    {
        Changed(nameof(CanFitMultiMode)); Changed(nameof(MultiInputSummary)); FitMultiModeCommand?.Refresh(); ClearMultiModeCommand?.Refresh();
    }
    private void RefreshMultiMode()
    {
        MultiPlot = MultiMode is null ? null : CreateMultiPlot(false); MultiResidualPlot = MultiMode is null ? null : CreateMultiPlot(true);
        foreach (var name in new[] { nameof(MultiMode), nameof(HasMultiMode), nameof(MultiRows), nameof(MultiSummary), nameof(MultiProvenance), nameof(MultiQuality), nameof(MultiPlot), nameof(MultiResidualPlot) }) Changed(name);
        RefreshMultiCommands();
    }
    private PlotModel CreateMultiPlot(bool residual)
    {
        var fit = MultiMode!.Fit;
        var model = new PlotModel { Title = residual ? "复数残差的幅值" : $"联合重构 · {MultiCurve.Label}", TitleFontSize = 15,
            DefaultFont = "Microsoft YaHei UI", DefaultFontSize = 11, Background = OxyColors.White, Culture = CultureInfo.InvariantCulture };
        model.Axes.Add(new LinearAxis { Position = AxisPosition.Bottom, Title = "频率 (Hz)", Minimum = fit.Samples[0].FrequencyHz, Maximum = fit.Samples[^1].FrequencyHz });
        model.Axes.Add(new LinearAxis { Position = AxisPosition.Left, Title = !residual && MultiCurve.Kind == CurveKind.Phase ? "相位 (°)" : "位移/力 (m/N)", StringFormat = "G4" });
        void Add(string title, IEnumerable<FrfSample> samples, OxyColor color, LineStyle style)
        {
            var line = new LineSeries { Title = title, Color = color, LineStyle = style, StrokeThickness = 1.7,
                CanTrackerInterpolatePoints = false, TrackerFormatString = "{0}\n频率: {2:0.######} Hz\n数值: {4:G8}" };
            foreach (var s in samples) line.Points.Add(new(s.FrequencyHz, residual ? s.Magnitude : MultiCurve.Kind switch
            { CurveKind.Phase => s.PhaseDegrees, CurveKind.Real => s.Value.Real, CurveKind.Imaginary => s.Value.Imaginary, _ => s.Magnitude }));
            model.Series.Add(line);
        }
        if (residual) Add("残差", fit.ResidualSamples, OxyColor.Parse("#9A4B08"), LineStyle.Solid);
        else
        {
            model.Legends.Add(new Legend { LegendPosition = LegendPosition.TopRight });
            Add("输入", fit.Input.Samples.Where(s => s.FrequencyHz >= fit.MinimumFrequencyHz && s.FrequencyHz <= fit.MaximumFrequencyHz), OxyColor.Parse("#2469A8"), LineStyle.Solid);
            Add("联合拟合", fit.Samples, OxyColor.Parse("#D97819"), LineStyle.Dash);
        }
        return model;
    }
}
