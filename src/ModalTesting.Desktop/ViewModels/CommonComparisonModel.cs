using System.ComponentModel;
using ModalTesting.Core.Models;
using OxyPlot;

namespace ModalTesting.Desktop.ViewModels;

public sealed record CommonPlotCard(CommonModalChannel Channel, PlotModel Primary, PlotModel? Phase)
{
    public string Title => Channel.Response + " ← " + Channel.Excitation;
    public string Detail => Channel.Name + (Channel.ErrorPercent is { } e ? $" · 误差 {e:G5}%" : " · 误差不可用");
    public bool HasPhase => Phase is not null;
    public double PrimaryHeight => HasPhase ? 155 : 270;
}

public sealed class CommonComparisonModel : INotifyPropertyChanged, IDisposable
{
    public event PropertyChangedEventHandler? PropertyChanged;
    public MainWindowViewModel Source { get; }
    public string[] Presentations { get; } = ["幅值 + 相位", "幅值", "相位", "实部", "虚部"];
    private string presentation = "幅值 + 相位";
    public string Presentation { get => presentation; set { if (Presentations.Contains(value) && presentation != value) { presentation = value; Rebuild(); Notify(nameof(Presentation)); } } }
    public IReadOnlyList<CommonPlotCard> Cards { get; private set; } = [];
    public string Summary => Source.CommonCurrentSummary;
    public string SelectedModeLabel => Source.CommonMode is { } m ? $"第 {m.Number} 阶 · {m.FrequencyHz:G8} Hz · 阻尼 {m.DampingPercent:G6}%" : "未选择模态";
    private CommonModalSnapshot? snapshot;
    private LinkedFrequencyPlots? linked;
    internal (double Low, double High)? FrequencyRange => linked?.Range;
    public RelayCommand ResetCommand { get; }
    public CommonComparisonModel(MainWindowViewModel source)
    {
        Source = source; ResetCommand = new(() => linked?.Reset(), () => Cards.Count > 0);
        Source.PropertyChanged += SourceChanged; Rebuild();
    }
    private void SourceChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(Source.CommonCurrent) or nameof(Source.CommonCompareOriginal)) Rebuild();
        else if (e.PropertyName == nameof(Source.CommonMode))
        {
            foreach (var plot in Plots()) CommonModalPlots.MarkMode(plot, Source.CommonMode, showLabel: false);
            Notify(nameof(SelectedModeLabel));
        }
    }
    private IEnumerable<PlotModel> Plots() => Cards.SelectMany(c => c.Phase is null ? new[] { c.Primary } : new[] { c.Primary, c.Phase });
    private void Rebuild()
    {
        var next = Source.CommonCurrent;
        var range = next is not null && snapshot?.Fingerprint == next.Fingerprint && snapshot.MinimumHz == next.MinimumHz && snapshot.MaximumHz == next.MaximumHz ? linked?.Range : null;
        linked?.Dispose(); linked = null; snapshot = next;
        var original = Source.CommonCompareOriginal ? Source.CommonOriginalSnapshot : null;
        Cards = next?.Channels.Select(c =>
        {
            var baseline = original?.Channels.FirstOrDefault(o => o.Definition.Id == c.Definition.Id);
            var pair = presentation == "幅值 + 相位";
            var primary = CommonModalPlots.Create(next, c, pair ? "幅值" : presentation, Source.CommonMode, baseline);
            var phase = pair ? CommonModalPlots.Create(next, c, "相位", Source.CommonMode, baseline) : null;
            primary.Title = "";
            primary.PlotMargins = new OxyThickness(74, 16, 12, pair ? 8 : 42);
            if (phase is not null)
            {
                primary.Axes[0].IsAxisVisible = false;
                phase.Title = ""; phase.Legends.Clear(); phase.PlotMargins = new OxyThickness(74, 8, 12, 42);
                phase.Axes[1].Minimum = -180; phase.Axes[1].Maximum = 180; phase.Axes[1].MajorStep = 180;
                CommonModalPlots.MarkMode(phase, Source.CommonMode, showLabel: false);
            }
            CommonModalPlots.MarkMode(primary, Source.CommonMode, showLabel: false);
            return new CommonPlotCard(c, primary, phase);
        }).ToArray() ?? [];
        if (next is not null)
        {
            linked = new(Plots(), next.MinimumHz, next.MaximumHz);
            if (range is { } r) linked.SetRange(r.Low, r.High);
        }
        foreach (var name in new[] { nameof(Cards), nameof(Summary), nameof(SelectedModeLabel) }) Notify(name);
        ResetCommand.Refresh();
    }
    private void Notify(string name) => PropertyChanged?.Invoke(this, new(name));
    public void Dispose() { Source.PropertyChanged -= SourceChanged; linked?.Dispose(); linked = null; }
}
