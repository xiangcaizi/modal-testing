using System.ComponentModel;
using ModalTesting.Core.Models;
using OxyPlot;

namespace ModalTesting.Desktop.ViewModels;

// Presentation only: no normalization, fitting, parameter conversion or result adoption.
public sealed class ModalPlotMode(int number, string key, double frequencyHz, double dampingRatio) : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    public int Number { get; private set; } = number;
    public string Key { get; } = key;
    public double FrequencyHz { get; private set; } = frequencyHz;
    public double DampingRatio { get; private set; } = dampingRatio;
    public double DampingPercent => DampingRatio * 100;
    public string Label => $"{Number} · {FrequencyHz:G6} Hz";
    internal void Update(ModalPlotMode mode)
    {
        if (Number == mode.Number && FrequencyHz == mode.FrequencyHz && DampingRatio == mode.DampingRatio) return;
        Number = mode.Number; FrequencyHz = mode.FrequencyHz; DampingRatio = mode.DampingRatio;
        foreach (var property in new[] { nameof(Number), nameof(FrequencyHz), nameof(DampingRatio), nameof(DampingPercent), nameof(Label) })
            PropertyChanged?.Invoke(this, new(property));
    }
}
public sealed record ModalPlotChoice(string Key, string Label);
public sealed record ModalPlotChannel(MeasurementDefinition Definition, string Response, string Excitation,
    IReadOnlyList<FrfSample> Input, IReadOnlyList<FrfSample> Samples, double? RelativeError,
    IReadOnlyList<FrfSample>? OriginalSamples = null)
{
    public string Name => Definition.Name;
    public double? ErrorPercent => RelativeError * 100;
}
public sealed record ModalPlotSnapshot(string Fingerprint, double MinimumHz, double MaximumHz, string Label,
    IReadOnlyList<ModalPlotChannel> Channels);
public sealed record ModalPlotCard(ModalPlotChannel Channel, PlotModel Primary, PlotModel? Phase)
{
    public string Title => Channel.Response + " ← " + Channel.Excitation;
    public string Detail => Channel.Name + (Channel.ErrorPercent is { } e ? $" · 误差 {e:G5}%" : " · 误差不可用");
    public bool HasPhase => Phase is not null;
}

/// <summary>Shared single-/multi-FRF viewing behavior; adapters retain their own result semantics.</summary>
public abstract partial class ModalComparisonModel : INotifyPropertyChanged, IDisposable
{
    public event PropertyChangedEventHandler? PropertyChanged;
    public MainWindowViewModel Source { get; }
    public abstract string Title { get; }
    public abstract string Summary { get; }
    public IReadOnlyList<ModalPlotChoice> Results { get; private set; } = [];
    protected abstract IReadOnlyList<ModalPlotChoice> ResultChoices();
    public abstract string? SelectedResultKey { get; set; }
    public IReadOnlyList<ModalPlotMode> Modes { get; private set; } = [];
    protected abstract IReadOnlyList<ModalPlotMode> ModeChoices();
    public abstract string? SelectedModeKey { get; set; }
    public abstract bool CompareOriginal { get; set; }
    public abstract bool CanCompareOriginal { get; }
    internal abstract bool PrepareExport();
    public ModalPlotMode? SelectedMode
    {
        get => Modes.FirstOrDefault(m => m.Key == SelectedModeKey);
        set { if (value is not null && Modes.Contains(value)) SelectedModeKey = value.Key; }
    }
    public string SelectedModeLabel => SelectedMode is { } m ? $"第 {m.Number} 阶 · {m.FrequencyHz:G8} Hz · 阻尼 {m.DampingPercent:G6}%" : "未选择模态";
    public string[] Presentations { get; } = ["幅值 + 相位", "幅值", "相位", "实部", "虚部"];
    private string presentation = "幅值 + 相位";
    public string Presentation { get => presentation; set { if (Presentations.Contains(value) && presentation != value) { presentation = value; Rebuild(); Notify(nameof(Presentation)); } } }
    public IReadOnlyList<ModalPlotCard> Cards { get; private set; } = [];
    private ModalPlotSnapshot? snapshot;
    private LinkedFrequencyPlots? linked;
    internal (double Low, double High)? FrequencyRange => linked?.Range;
    internal (string Fingerprint, double MinimumHz, double MaximumHz)? InputIdentity =>
        snapshot is { } s ? (s.Fingerprint, s.MinimumHz, s.MaximumHz) : null;
    public RelayCommand ResetCommand { get; }
    protected ModalComparisonModel(MainWindowViewModel source)
    {
        Source = source; ResetCommand = new(ResetViewerZoom, () => Cards.Count > 0);
        ApplyViewRangeCommand = new(ApplyViewRange, () => HasViewRange && ViewRangeError.Length == 0);
        PreviousViewCommand = new(PreviousView, () => HasViewRange && viewHistory.CanGoBack);
        LocateModeCommand = new(LocateMode, () => HasViewRange && SelectedMode is { } m &&
            double.IsFinite(m.FrequencyHz) && m.FrequencyHz >= snapshot!.MinimumHz && m.FrequencyHz <= snapshot.MaximumHz);
        Source.PropertyChanged += SourceChanged;
        verticalViews.Changed += UpdateOrdinateMargins;
    }
    protected abstract void SourceChanged(object? sender, PropertyChangedEventArgs e);
    protected abstract ModalPlotSnapshot? Snapshot();
    private IEnumerable<PlotModel> Plots() => Cards.SelectMany(c => c.Phase is null ? new[] { c.Primary } : new[] { c.Primary, c.Phase });
    protected void UpdateMode()
    {
        foreach (var plot in Plots()) ModalResultPlots.MarkMode(plot, SelectedMode, showLabel: false);
        Notify(nameof(SelectedModeKey)); Notify(nameof(SelectedMode)); Notify(nameof(SelectedModeLabel));
        LocateModeCommand.Refresh();
    }
    protected void Rebuild()
    {
        var next = Snapshot();
        var sameInput = next is not null && snapshot?.Fingerprint == next.Fingerprint && snapshot.MinimumHz == next.MinimumHz && snapshot.MaximumHz == next.MaximumHz;
        verticalViews.BeginUpdate(next is null ? null : (next.Fingerprint, next.MinimumHz, next.MaximumHz));
        // WPF keeps selection by item identity. Reuse unchanged choices across repeated source notifications.
        var results = ResultChoices().Select(r => Results.FirstOrDefault(old => old == r) ?? r).ToArray();
        var modes = ModeChoices().Select(m =>
        {
            var existing = sameInput ? Modes.FirstOrDefault(old => old.Key == m.Key) : null;
            if (existing is null) return m;
            existing.Update(m); return existing;
        }).ToArray();
        var resultsChanged = !Results.SequenceEqual(results); var modesChanged = !Modes.SequenceEqual(modes);
        if (resultsChanged) Results = results;
        if (modesChanged) Modes = modes;
        var range = sameInput ? linked?.Range : null;
        ReleaseLinkedPlots(); snapshot = next;
        Cards = next?.Channels.Select(c =>
        {
            var pair = presentation == "幅值 + 相位";
            var primary = ModalResultPlots.Create(next, c, pair ? "幅值" : presentation, SelectedMode);
            var phase = pair ? ModalResultPlots.Create(next, c, "相位", SelectedMode) : null;
            primary.Title = ""; primary.PlotMargins = new OxyThickness(74, 16, 12, pair ? 8 : 42);
            if (phase is not null)
            {
                primary.Axes[0].IsAxisVisible = false;
                phase.Title = ""; phase.Legends.Clear(); phase.PlotMargins = new OxyThickness(74, 8, 12, 42);
                phase.Axes[1].Minimum = -180; phase.Axes[1].Maximum = 180; phase.Axes[1].IntervalLength = 30;
                ModalResultPlots.MarkMode(phase, SelectedMode, showLabel: false);
            }
            ModalResultPlots.MarkMode(primary, SelectedMode, showLabel: false);
            return new ModalPlotCard(c, primary, phase);
        }).ToArray() ?? [];
        AttachVerticalViews();
        if (next is not null)
        {
            linked = new(Plots(), next.MinimumHz, next.MaximumHz);
            if (range is { } r) linked.SetRange(r.Low, r.High);
            linked.RangeChanged += ViewRangeChanged;
        }
        if (!sameInput) { viewHistory.Reset(linked?.Range); SyncViewRange(); }
        else viewHistory.BreakGroup();
        RefreshViewRange();
        if (resultsChanged) Notify(nameof(Results));
        if (modesChanged) Notify(nameof(Modes));
        foreach (var name in new[] { nameof(Cards), nameof(Summary), nameof(SelectedResultKey), nameof(SelectedModeKey), nameof(SelectedMode), nameof(SelectedModeLabel), nameof(CanCompareOriginal), nameof(CompareOriginal) }) Notify(name);
        ResetCommand.Refresh();
    }
    protected void Notify(string name) => PropertyChanged?.Invoke(this, new(name));
    public void Dispose()
    {
        Source.PropertyChanged -= SourceChanged; ReleaseLinkedPlots();
        verticalViews.Changed -= UpdateOrdinateMargins; verticalViews.Dispose();
        viewHistory.Reset(null);
    }
}
