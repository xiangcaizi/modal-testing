using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.ComponentModel;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using OxyPlot;
using OxyPlot.Annotations;
using OxyPlot.Axes;
using OxyPlot.Wpf;
using ModalTesting.Desktop.ViewModels;

namespace ModalTesting.Desktop.Views;
public partial class SignalTransferView : UserControl
{
    private PlotView? draggingPlot;
    private PlotModel? draggingModel;
    private SignalTransferEditorModel? draggingEditor;
    private Axis[] draggingAxes = [];
    private double bandStart;
    private double bandStartScreen;
    private RectangleAnnotation? draggingBand;
    private void FocusBand_Click(object sender, RoutedEventArgs e) => Editor?.FocusBand();
    private void ResetBand_Click(object sender, RoutedEventArgs e) => Editor?.ResetInitialBand();
    private void ResetZoom_Click(object sender, RoutedEventArgs e) => Editor?.ResetFrequencyZoom();
    private void BandDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not PlotView plot || !BeginBandSelection(plot, e.GetPosition(plot))) return;
        plot.CaptureMouse(); e.Handled=true;
    }
    internal bool BeginBandSelection(PlotView plot, Point point)
    {
        ClearDrag();
        if (Editor is not { SelectBand:true,CanSelectBand:true } || plot.Model is not { } model || !model.PlotArea.Contains(point.X,point.Y)) return false;
        bandStartScreen=point.X; bandStart=model.Axes[0].InverseTransform(point.X);
        draggingPlot=plot; draggingModel=model; draggingEditor=Editor;
        draggingAxes=model.Axes.ToArray();
        // A screen coordinate is valid only for the viewport in which the drag began.
#pragma warning disable CS0618 // OxyPlot 2.2; the replacement API targets 4.0.
        foreach (var axis in draggingAxes) axis.AxisChanged += BandAxisChanged;
#pragma warning restore CS0618
        plot.SizeChanged += BandPlotSizeChanged;
        draggingBand=new RectangleAnnotation { MinimumX=bandStart,MaximumX=bandStart,Fill=OxyColor.FromAColor(55,OxyColors.SteelBlue) };
        model.Annotations.Add(draggingBand); return true;
    }
    private void BandMove(object sender,MouseEventArgs e)
    {
        if (!IsCurrentBandGesture) { ClearDrag(); return; }
        var model=draggingModel!;
        var end=model.Axes[0].InverseTransform(Math.Clamp(e.GetPosition(draggingPlot).X,model.PlotArea.Left,model.PlotArea.Right));
        draggingBand!.MinimumX=Math.Min(bandStart,end); draggingBand.MaximumX=Math.Max(bandStart,end); model.InvalidatePlot(false); e.Handled=true;
    }
    private void BandUp(object sender,MouseButtonEventArgs e)
    {
        if (draggingPlot is { } plot && FinishBandSelection(e.GetPosition(plot))) e.Handled=true;
    }
    internal bool FinishBandSelection(Point point)
    {
        if (!IsCurrentBandGesture) { ClearDrag(); return false; }
        var model=draggingModel!; var editor=draggingEditor!;
        var start=bandStart; var moved=Math.Abs(point.X-bandStartScreen)>=SystemParameters.MinimumHorizontalDragDistance;
        var end=model.Axes[0].InverseTransform(Math.Clamp(point.X,model.PlotArea.Left,model.PlotArea.Right));
        // Updating the band can synchronously rebuild bindings. End the gesture against its original
        // plot before publishing the selection, never against a replacement PlotView.Model.
        ClearDrag(); if(moved) editor.SetBandFromPlot(start,end); return true;
    }
    private bool IsCurrentBandGesture => draggingBand is not null && draggingModel is not null &&
        ReferenceEquals(draggingPlot?.Model, draggingModel) && ReferenceEquals(Editor, draggingEditor) &&
        draggingEditor is { SelectBand: true, CanSelectBand: true };
    private void BandLostCapture(object sender,MouseEventArgs e) => ClearDrag();
    private void BandAxisChanged(object? sender, AxisChangedEventArgs e) => ClearDrag();
    private void BandPlotSizeChanged(object sender, SizeChangedEventArgs e) => ClearDrag();
    private void ClearDrag()
    {
        var plot=draggingPlot; var model=draggingModel; var band=draggingBand;
        draggingPlot=null; draggingModel=null; draggingEditor=null; draggingBand=null;
#pragma warning disable CS0618
        foreach (var axis in draggingAxes) axis.AxisChanged -= BandAxisChanged;
#pragma warning restore CS0618
        draggingAxes=[];
        if(plot is not null) plot.SizeChanged -= BandPlotSizeChanged;
        if(model is not null && band is not null) { model.Annotations.Remove(band); model.InvalidatePlot(false); }
        if(plot?.IsMouseCaptured == true) plot.ReleaseMouseCapture();
    }
    private SignalTransferEditorModel? Editor => DataContext as SignalTransferEditorModel;
    private SignalTransferEditorModel? observed;
    private bool candidateSelectionQueued;
    public SignalTransferView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => ObserveEditor(Editor);
        Loaded += (_, _) => ObserveEditor(Editor);
        Unloaded += (_, _) => ObserveEditor(null);
        IsVisibleChanged += (_, _) => { if (!IsVisible) ClearDrag(); };
        FrequencyContentScroll.ScrollChanged += (_, e) =>
        {
            if (ReferenceEquals(e.OriginalSource, FrequencyContentScroll) && (e.VerticalChange != 0 || e.HorizontalChange != 0)) ClearDrag();
        };
        PreviewKeyDown += (_, e) => { if(e.Key==Key.Escape && draggingPlot is not null) { ClearDrag(); e.Handled=true; } };
    }
    private void ObserveEditor(SignalTransferEditorModel? editor)
    {
        ClearDrag();
        if (observed is not null) observed.PropertyChanged -= EditorChanged;
        observed = editor;
        if (observed is not null) observed.PropertyChanged += EditorChanged;
        QueueCandidateSelection();
    }
    private void EditorChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (draggingPlot is not null && (e.PropertyName is nameof(SignalTransferEditorModel.Curve)
            or nameof(SignalTransferEditorModel.ResultIndex) or nameof(SignalTransferEditorModel.Results)
            or nameof(SignalTransferEditorModel.H1Plot) or nameof(SignalTransferEditorModel.CoherencePlot)
            or nameof(SignalTransferEditorModel.ForceSpectrumPlot) or nameof(SignalTransferEditorModel.ResponseSpectrumPlot)
            or nameof(SignalTransferEditorModel.TabIndex) or nameof(SignalTransferEditorModel.ChartTabIndex)
            || !IsCurrentBandGesture)) ClearDrag();
        if (e.PropertyName is nameof(SignalTransferEditorModel.ImpactRows) or nameof(SignalTransferEditorModel.ImpactIndex)) QueueCandidateSelection();
    }
    private void QueueCandidateSelection()
    {
        if (candidateSelectionQueued) return;
        candidateSelectionQueued = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            candidateSelectionQueued = false;
            if (!IsLoaded || observed is null || !ReferenceEquals(Editor, observed)) return;
            var index = observed.ImpactIndex >= 0 && observed.ImpactIndex < ImpactList.Items.Count ? observed.ImpactIndex : -1;
            // Rebuilding immutable review rows can leave WPF with a blank selection after bindings settle.
            var item = index < 0 ? null : ImpactList.Items[index];
            if (!ReferenceEquals(ImpactList.SelectedItem, item)) ImpactList.SetCurrentValue(Selector.SelectedItemProperty, item);
            if (ImpactList.SelectedIndex != index) ImpactList.SetCurrentValue(Selector.SelectedIndexProperty, index);
        }));
    }
    public SignalTransferView(SignalTransferEditorModel editor) : this() => DataContext = editor;
    private async void Compute_Click(object sender, RoutedEventArgs e)
    { if (Editor is { } editor && await editor.Owner.ComputeSignalTransferAsync(editor) && ReferenceEquals(Editor, editor)) editor.TabIndex = 2; }
    private void Add_Click(object sender, RoutedEventArgs e)
    { if (Editor is { } editor && !editor.Owner.AddSignalTransferMeasurements(editor, false)) editor.TabIndex = 3; }
    private async void DetectImpacts_Click(object sender, RoutedEventArgs e)
    { if (Editor is { } editor && await editor.Owner.DetectSignalImpactsAsync(editor) && ReferenceEquals(Editor, editor) && editor.ImpactRows.Count > 0) editor.ImpactTabIndex = 1; }
    private void AcceptClean_Click(object sender, RoutedEventArgs e) => Editor?.AcceptCleanImpacts();
    private void AcceptImpact_Click(object sender, RoutedEventArgs e) => Editor?.DecideImpact(true);
    private void RejectImpact_Click(object sender, RoutedEventArgs e) => Editor?.DecideImpact(false);
    private async void PreviewImpact_Click(object sender, RoutedEventArgs e)
    { if (Editor is { } editor && await editor.Owner.PreviewSignalImpactAsync(editor) && ReferenceEquals(Editor, editor)) editor.ImpactTabIndex = 2; }
    private void ResetImpactZoom_Click(object sender, RoutedEventArgs e) => Editor?.ResetImpactZoom();
    private void PlotViewChanged(object sender, System.Windows.Input.MouseEventArgs e)
    { var editor = Editor; Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, new Action(() => editor?.NotifyPlotViewChanged())); }
    private void Cancel_Click(object sender, RoutedEventArgs e) => Editor?.Owner.StopSignalOperation();
    private void Back_Click(object sender, RoutedEventArgs e) { if (Editor is { } editor) editor.Owner.SelectedTab = 10; }
}
