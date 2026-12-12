using ModalTesting.Core.Models;
using OxyPlot;
using OxyPlot.Axes;
using OxyPlot.Legends;
using OxyPlot.Series;

namespace ModalTesting.Desktop.ViewModels;
public sealed record SingleChainOption(string Key, string Label);
public sealed partial class MainWindowViewModel
{
    public SingleRepresentativeAssessment? SingleRepresentatives { get; private set; }
    public IReadOnlyList<SingleChainOption> SingleChainOptions => AdvancedRows.GroupBy(r => r.ChainKey)
        .Select(g =>
        {
            var choice = SingleRepresentatives?.Choices.FirstOrDefault(c => c.ChainKey == g.Key);
            var representative = g.FirstOrDefault(r => r.Pole.Key == choice?.BaselineKey) ?? g.OrderByDescending(r => r.Pole.Order).First();
            return new SingleChainOption(g.Key, $"{representative.Pole.FrequencyHz:G6} Hz · {g.Count()} 个阶次候选");
        }).ToArray();
    public string? SingleChainKey
    {
        get => advancedCandidate?.ChainKey;
        set
        {
            if (IsBusy || value == SingleChainKey) return;
            var choice = SingleRepresentatives?.Choices.FirstOrDefault(c => c.ChainKey == value);
            AdvancedCandidate = AdvancedRows.FirstOrDefault(r => r.Pole.Key == choice?.BaselineKey) ?? AdvancedRows.LastOrDefault(r => r.ChainKey == value);
        }
    }
    public IReadOnlyList<AdvancedPoleRow> SingleChainRows => AdvancedRows.Where(r => r.ChainKey == SingleChainKey).OrderBy(r => r.Pole.Order).ToArray();
    public string SingleChainChoiceSummary
    {
        get
        {
            var choice = SingleRepresentatives?.Choices.FirstOrDefault(c => c.ChainKey == SingleChainKey);
            return choice is null ? "本链没有满足当前推荐条件的候选；可查看全部阶次并人工复核。" :
                $"满足推荐 {choice.EligibleCount} 阶；默认代表 {choice.BaselineKey.Split(':')[0]} 阶，链内一致性代表 {choice.CentralKey.Split(':')[0]} 阶。\n" +
                $"合格候选频率跨度 {choice.FrequencySpread:P3}，阻尼相对跨度 {choice.DampingSpread:P2}；这是跨阶波动，不是置信区间。";
        }
    }
    public PlotModel? SingleChainTrendPlot { get; private set; }
    public PlotModel? SingleChainLocalPlot { get; private set; }
    public RelayCommand SuggestCentralRepresentativesCommand { get; private set; } = null!;
    public RelayCommand SelectOnlyCurrentChainPoleCommand { get; private set; } = null!;
    private bool CanSelectChain => !IsBusy && HasAdvancedScan && !SingleScanPending && !SingleCandidatePolicyPending;
    private void InitializeSingleChain()
    {
        SuggestCentralRepresentativesCommand = new(() =>
        {
            if (!CanSelectChain || SingleRepresentatives is null) return;
            var keys = SingleRepresentatives.CentralKeys.ToHashSet();
            foreach (var row in AdvancedRows) row.Included = keys.Contains(row.Pole.Key);
            StatusText = "已按链内一致性更新待重构勾选；质量门槛不变，原重构与精修保留。该选择不保证参数更准确。";
        }, () => CanSelectChain && AdvancedModal?.CandidateReview is not null && SingleRepresentatives?.Choices.Count > 0);
        SelectOnlyCurrentChainPoleCommand = new(() =>
        {
            if (!CanSelectChain || advancedCandidate is not { } selected) return;
            foreach (var row in AdvancedRows.Where(r => r.ChainKey == selected.ChainKey)) row.Included = ReferenceEquals(row, selected);
            StatusText = "已替换本链的待重构代表；其他链、已提交重构与精修保留。";
        }, () => CanSelectChain && advancedCandidate is not null);
    }
    private void NotifySingleChainCommands()
    { SuggestCentralRepresentativesCommand?.Refresh(); SelectOnlyCurrentChainPoleCommand?.Refresh(); }
    private void RefreshSingleChain()
    {
        SingleChainTrendPlot = null; SingleChainLocalPlot = SingleCandidateLocalPlot is { } local ? CopyCandidatePlot(local) : null;
        if (advancedCandidate is { } selected)
        {
            var plot = new PlotModel { Title = "同一匹配链 · 跨阶参数", TitleFontSize = 13, DefaultFont = "Microsoft YaHei UI", Background = OxyColors.White };
            plot.Axes.Add(new LinearAxis { Key = "order", Position = AxisPosition.Bottom, Title = "模型阶次", Minimum = SingleChainRows[0].Pole.Order - 1, Maximum = SingleChainRows[^1].Pole.Order + 1, MajorStep = 2 });
            plot.Axes.Add(new ModalPlotAxis { Key = "frequency", Position = AxisPosition.Left, Title = "频率 (Hz)", StartPosition = .56, EndPosition = 1, StringFormat = "G5", MinimumSignificantDigits = 5 });
            plot.Axes.Add(new ModalPlotAxis { Key = "damping", Position = AxisPosition.Left, Title = "阻尼 (%)", StartPosition = 0, EndPosition = .42, StringFormat = "G4" });
            foreach (var (key, color) in new[] { ("frequency", OxyColor.Parse("#2458A6")), ("damping", OxyColor.Parse("#B76816")) })
            {
                double Value(AdvancedPoleRow r) => key == "frequency" ? r.Pole.FrequencyHz : r.Pole.DampingPercent;
                var line = new ViewportLineSeries { Title = key == "frequency" ? "链内候选 · 频率" : "链内候选 · 阻尼",
                    XAxisKey = "order", YAxisKey = key, Color = color, MarkerType = MarkerType.Circle, MarkerSize = 3,
                    LineStyle = key == "frequency" ? LineStyle.Solid : LineStyle.Dash };
                ModalCandidateSelection.ConfigureOrderTrendTracker(line, key == "damping");
                line.Points.AddRange(SingleChainRows.Select(r => new DataPoint(r.Pole.Order, Value(r)))); plot.Series.Add(line);
                var focus = new ScatterSeries { Title = "当前查看", XAxisKey = "order", YAxisKey = key, MarkerType = MarkerType.Diamond, MarkerFill = OxyColors.DarkRed, MarkerSize = 6 };
                ModalCandidateSelection.ConfigureOrderTrendTracker(focus, key == "damping");
                focus.Points.Add(new(selected.Pole.Order, Value(selected))); plot.Series.Add(focus);
            }
            SingleChainTrendPlot = plot;
        }
        foreach (var name in new[] { nameof(SingleChainOptions), nameof(SingleChainKey), nameof(SingleChainRows), nameof(SingleChainChoiceSummary), nameof(SingleChainTrendPlot), nameof(SingleChainLocalPlot) }) Changed(name);
        NotifySingleChainCommands();
    }
    private static PlotModel CopyCandidatePlot(PlotModel source)
    {
        var copy = new PlotModel { Title = source.Title, TitleFontSize = 13, DefaultFont = source.DefaultFont, Background = OxyColors.White };
        foreach (var axis in source.Axes)
        {
            Axis a = axis is LogarithmicAxis ? new LogarithmicAxis() : new ModalPlotAxis();
            a.Position = axis.Position; a.Title = axis.Title; a.Minimum = axis.Minimum; a.Maximum = axis.Maximum; a.StringFormat = axis.StringFormat; copy.Axes.Add(a);
        }
        copy.Legends.Add(new Legend { LegendPosition = LegendPosition.TopCenter, LegendPlacement = LegendPlacement.Outside, LegendOrientation = LegendOrientation.Horizontal, LegendFontSize = 10 });
        foreach (var line in source.Series.OfType<LineSeries>())
        {
            var clone = new ViewportLineSeries { Title = line.Title, Color = line.Color, LineStyle = line.LineStyle,
                StrokeThickness = line.StrokeThickness, CanTrackerInterpolatePoints = line.CanTrackerInterpolatePoints, TrackerFormatString = line.TrackerFormatString };
            clone.Points.AddRange(line.Points); copy.Series.Add(clone);
        }
        return copy;
    }
}
