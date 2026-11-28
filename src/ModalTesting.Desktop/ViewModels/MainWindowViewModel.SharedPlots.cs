using System.Globalization;
using System.Numerics;
using ModalTesting.Core.Models;
using OxyPlot;
using OxyPlot.Annotations;
using OxyPlot.Axes;

namespace ModalTesting.Desktop.ViewModels;

public sealed partial class MainWindowViewModel
{
    private string sharedCurve = "幅值";
    private double? sharedCursorFrequency;
    public IReadOnlyList<string> SharedCurveChoices => PolyCurveChoices;
    public string SharedCurve { get => sharedCurve; set { if (!IsBusy && SharedCurveChoices.Contains(value) && Set(ref sharedCurve, value)) RebuildSharedAdvancedPlots(); } }
    public string SharedCursorSummary { get; private set; } = "单击重构曲线定位频率，输入和残差共用游标。";
    public string SharedInputError { get; private set; } = "";
    public RelayCommand FocusSharedPoleCommand { get; private set; } = null!;
    public RelayCommand ResetSharedZoomCommand { get; private set; } = null!;
    private void InitializeSharedPlots()
    {
        FocusSharedPoleCommand = new(() =>
        {
            if (SharedCandidate is not { } row || AdvancedSharedModal is not { } result) return;
            var options = result.Input.Options; var p = row.Pole;
            var halfWidth = Math.Max(4 * p.FrequencyHz * p.DampingRatio, (options.MaximumHz - options.MinimumHz) * .01);
            SharedAdvancedStabilityPlot?.Axes.First(a => a.Position == AxisPosition.Bottom).Zoom(
                Math.Max(options.MinimumHz, p.FrequencyHz - halfWidth), Math.Min(options.MaximumHz, p.FrequencyHz + halfWidth));
            SharedAdvancedStabilityPlot?.InvalidatePlot(false); SetSharedCursor(p.FrequencyHz);
        }, () => !IsBusy && SharedCandidate is not null);
        ResetSharedZoomCommand = new(() => { SharedAdvancedStabilityPlot?.ResetAllAxes(); SharedAdvancedStabilityPlot?.InvalidatePlot(false); }, () => SharedAdvancedStabilityPlot is not null);
    }
    private ModalScanOptions ParseSharedScanOptions() => new(ModalScanInput.Number(SharedMinimum, "起始频率"), ModalScanInput.Number(SharedMaximum, "截止频率"),
        ModalScanInput.Integer(SharedLowOrder, "起始模型阶次"), ModalScanInput.Integer(SharedHighOrder, "最高模型阶次"),
        ModalScanInput.Number(SharedFrequencyTolerance, "频率容差") / 100, ModalScanInput.Number(SharedDampingTolerance, "阻尼容差") / 100,
        ModalScanInput.Integer(SharedStableTransitions, "连续通过次数"));
    private void ValidateSharedDraftInput()
    {
        try
        {
            if (SharedSource.Kind != MultiModeSource.ImportedFrf) throw new ArgumentException("请先将 H1 加入工程，再选择“当前频响项”进行共享极点识别。");
            var options = ParseSharedScanOptions(); ParseSharedConsistencyOptions();
            var ids = SharedSelections.Where(s => s.IsSelected).Select(s => s.Id).ToHashSet();
            _ = new AdvancedSharedModalInput(measurements.Where(m => ids.Contains(m.Definition.Id)), options, true);
            SharedInputError = SharedReferenceConfirmed ? "" : ReferenceConfirmationError;
        }
        catch (Exception e) when (e is ArgumentException or FormatException or OverflowException) { SharedInputError = e.Message; }
        Changed(nameof(SharedInputError)); Changed(nameof(CommonInputError)); FocusSharedPoleCommand?.Refresh(); ResetSharedZoomCommand?.Refresh();
    }
    private static double ModalCurveValue(Complex value, string curve) => curve switch
    { "相位" => value.Magnitude == 0 ? double.NaN : value.Phase * 180 / Math.PI, "实部" => value.Real, "虚部" => value.Imaginary, _ => value.Magnitude };
    private static string ModalComplexText(Complex z) => $"{z.Magnitude:G6} m/N，{(z.Magnitude == 0 ? "相位不可用" : (z.Phase * 180 / Math.PI).ToString("G6") + "°")}";
    public void SetSharedCursor(double frequency)
    {
        if (!double.IsFinite(frequency) || AdvancedSharedModal is not { } result) return;
        sharedCursorFrequency = result.Scan.Band.MinBy(p => Math.Abs(p.FrequencyHz - frequency)).FrequencyHz;
        UpdateSharedCursor();
    }
    private void UpdateSharedCursor()
    {
        foreach (var plot in new[] { SharedAdvancedFitPlot, SharedAdvancedResidualPlot }.Where(p => p is not null))
        {
            foreach (var old in plot!.Annotations.Where(a => Equals(a.Tag, "shared-cursor") || sharedCursorFrequency is not null && Equals(a.Tag, "candidate-frequency")).ToArray()) plot.Annotations.Remove(old);
            if (sharedCursorFrequency is { } f) plot.Annotations.Add(new LineAnnotation { Tag = "shared-cursor", Type = LineAnnotationType.Vertical, X = f, Color = OxyColors.MediumPurple, LineStyle = LineStyle.Solid, StrokeThickness = 1.5 });
            plot.InvalidatePlot(false);
        }
        SharedCursorSummary = "单击重构曲线定位频率，输入和残差共用游标。";
        if (sharedCursorFrequency is { } value && AdvancedSharedModal is { } r && sharedAdvancedPoint is { } point)
        {
            var index = r.Input.Channels.ToList().FindIndex(c => c.Definition.Id == point.Id);
            var channel = r.Channels[index]; var k = channel.Band.ToList().FindIndex(p => p.FrequencyHz == value);
            if (k >= 0) SharedCursorSummary = $"游标 {value:G9} Hz · 输入 {ModalComplexText(channel.Band[k].Value)}" +
                (channel.Selected.Count > 0 ? $" · 重构 {ModalComplexText(channel.Samples[k].Value)}" : "") +
                (r.Refinement is { } refined ? $" · 精修 {ModalComplexText(refined.Samples[index][k].Value)}" : "");
        }
        Changed(nameof(SharedCursorSummary));
    }
}
