using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using OxyPlot;
using OxyPlot.Annotations;
using OxyPlot.Wpf;
using ModalTesting.Desktop.ViewModels;

namespace ModalTesting.Desktop.Views;
public partial class SignalTransferView : UserControl
{
    private PlotView? draggingPlot;
    private double bandStart;
    private double bandStartScreen;
    private RectangleAnnotation? draggingBand;
    private void FocusBand_Click(object sender, RoutedEventArgs e) => Editor?.FocusBand();
    private void ResetBand_Click(object sender, RoutedEventArgs e) => Editor?.ResetInitialBand();
    private void ResetZoom_Click(object sender, RoutedEventArgs e) => Editor?.ResetFrequencyZoom();
    private void BandDown(object sender, MouseButtonEventArgs e)
    {
        if (Editor is not { SelectBand:true,CanSelectBand:true } || sender is not PlotView { Model: { } model } plot) return;
        var point=e.GetPosition(plot); if(!model.PlotArea.Contains(point.X,point.Y)) return;
        bandStartScreen=point.X; bandStart=model.Axes[0].InverseTransform(point.X); draggingPlot=plot;
        draggingBand=new RectangleAnnotation { MinimumX=bandStart,MaximumX=bandStart,Fill=OxyColor.FromAColor(55,OxyColors.SteelBlue) };
        model.Annotations.Add(draggingBand); plot.CaptureMouse(); e.Handled=true;
    }
    private void BandMove(object sender,MouseEventArgs e)
    {
        if(draggingPlot?.Model is not { } model || draggingBand is null) return;
        var end=model.Axes[0].InverseTransform(Math.Clamp(e.GetPosition(draggingPlot).X,model.PlotArea.Left,model.PlotArea.Right));
        draggingBand.MinimumX=Math.Min(bandStart,end); draggingBand.MaximumX=Math.Max(bandStart,end); model.InvalidatePlot(false); e.Handled=true;
    }
    private void BandUp(object sender,MouseButtonEventArgs e)
    {
        if(draggingPlot?.Model is not { } model) return;
        var plot=draggingPlot; var end=model.Axes[0].InverseTransform(Math.Clamp(e.GetPosition(plot).X,model.PlotArea.Left,model.PlotArea.Right));
        if(Math.Abs(e.GetPosition(plot).X-bandStartScreen)>=SystemParameters.MinimumHorizontalDragDistance) Editor?.SetBandFromPlot(bandStart,end);
        ClearDrag(); plot.ReleaseMouseCapture(); e.Handled=true;
    }
    private void BandLostCapture(object sender,MouseEventArgs e) => ClearDrag();
    private void ClearDrag()
    {
        if(draggingPlot?.Model is { } model && draggingBand is not null) { model.Annotations.Remove(draggingBand); model.InvalidatePlot(false); }
        draggingPlot=null; draggingBand=null;
    }
    private SignalTransferEditorModel? Editor => DataContext as SignalTransferEditorModel;
    public SignalTransferView()
    {
        InitializeComponent();
        PreviewKeyDown += (_, e) => { if(e.Key==Key.Escape && draggingPlot is { } plot) { ClearDrag(); plot.ReleaseMouseCapture(); e.Handled=true; } };
    }
    public SignalTransferView(SignalTransferEditorModel editor) : this() => DataContext = editor;
    private async void Compute_Click(object sender, RoutedEventArgs e)
    { if (Editor is { } editor) { await editor.Owner.ComputeSignalTransferAsync(editor); if (ReferenceEquals(Editor, editor) && editor.HasResults) TransferTabs.SelectedIndex = 2; } }
    private void Add_Click(object sender, RoutedEventArgs e)
    { if (Editor is { } editor && !editor.Owner.AddSignalTransferMeasurements(editor, false)) TransferTabs.SelectedIndex = 3; }
    private async void DetectImpacts_Click(object sender, RoutedEventArgs e)
    { if (Editor is { } editor) { await editor.Owner.DetectSignalImpactsAsync(editor); if (ReferenceEquals(Editor, editor) && editor.ImpactRows.Count > 0) ImpactTabs.SelectedIndex = 1; } }
    private void AcceptClean_Click(object sender, RoutedEventArgs e) => Editor?.AcceptCleanImpacts();
    private void AcceptImpact_Click(object sender, RoutedEventArgs e) => Editor?.DecideImpact(true);
    private void RejectImpact_Click(object sender, RoutedEventArgs e) => Editor?.DecideImpact(false);
    private async void PreviewImpact_Click(object sender, RoutedEventArgs e)
    { if (Editor is { } editor) { await editor.Owner.PreviewSignalImpactAsync(editor); if (ReferenceEquals(Editor, editor) && editor.ImpactPlot is not null) ImpactTabs.SelectedIndex = 2; } }
    private void PlotViewChanged(object sender, System.Windows.Input.MouseEventArgs e)
    { var editor = Editor; Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, new Action(() => editor?.NotifyPlotViewChanged())); }
    private void Cancel_Click(object sender, RoutedEventArgs e) => Editor?.Owner.StopSignalOperation();
    private void Back_Click(object sender, RoutedEventArgs e) { if (Editor is { } editor) editor.Owner.SelectedTab = 10; }
}
