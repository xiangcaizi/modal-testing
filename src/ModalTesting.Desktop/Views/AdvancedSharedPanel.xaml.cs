using System.Windows.Controls;
namespace ModalTesting.Desktop.Views;
public partial class AdvancedSharedPanel : UserControl
{
    public AdvancedSharedPanel()
    {
        InitializeComponent();
        ResultTableCopy.Enable(SharedRefinementErrorsTable, text => RefinementErrorsCopyStatus.Text = text);
        ResultTableSort.Enable(SharedRefinementErrorsTable);
    }
    private void ShowCandidateEvidence(object sender,System.Windows.RoutedEventArgs e)
    { CandidateResponseEvidence.IsExpanded=true;CandidateResponseEvidence.UpdateLayout();CandidateResponseEvidence.BringIntoView(); }
    private void ShowRefinementReview(object sender,System.Windows.RoutedEventArgs e)
    {
        if(DataContext is not ModalTesting.Desktop.ViewModels.MainWindowViewModel vm || vm.RefinementReviewPoles.FirstOrDefault(p=>p.Evidence.PoleKey==vm.SharedCandidate?.Pole.Key) is not { } row)return;
        vm.CommonWorkflowStep=2; vm.RefinementReviewPole=row;
        RefinementQuality.IsExpanded=true;RefinementQuality.UpdateLayout();RefinementQuality.BringIntoView();
    }
    private System.Windows.Point? curveDown;
    private object? curveSender;
    private void CurveDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    { curveSender=sender; curveDown=e.GetPosition((System.Windows.IInputElement)sender); }
    private void CurveClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (sender is OxyPlot.Wpf.PlotView plot && ReferenceEquals(curveSender,sender) && curveDown is { } start && (e.GetPosition(plot)-start).Length<=4 &&
            DataContext is ModalTesting.Desktop.ViewModels.MainWindowViewModel { IsBusy:false } vm && plot.Model?.Axes.FirstOrDefault(a=>a.Position==OxyPlot.Axes.AxisPosition.Bottom) is { } axis)
            vm.SetSharedCursor(axis.InverseTransform(e.GetPosition(plot).X));
        curveDown=null; curveSender=null;
    }
    private System.Windows.Point? poleDown;
    private void PoleDown(object sender, System.Windows.Input.MouseButtonEventArgs e) => poleDown=e.GetPosition(StabilityPlot);
    private void PoleUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        var position=e.GetPosition(StabilityPlot);
        if (TogglePoleAt(poleDown, position)) e.Handled=true;
        poleDown=null;
    }
    internal bool TogglePoleAt(System.Windows.Point? down, System.Windows.Point position)
    {
        if (!PolePlotInteraction.Click(down, position) || DataContext is not ModalTesting.Desktop.ViewModels.MainWindowViewModel { IsBusy: false } vm ||
            PolePlotInteraction.Hit(StabilityPlot, position, vm.SharedAdvancedRows) is not { } key) return false;
        vm.ToggleSharedPole(key); return true;
    }
}
