using System.Windows;
using System.Windows.Controls;
using ModalTesting.Desktop.ViewModels;
using OxyPlot.Axes;
namespace ModalTesting.Desktop.Views;
public partial class PolyreferencePanel : UserControl
{
    public PolyreferencePanel() => InitializeComponent();
    private void MatrixDynamicsOpened(object sender, RoutedEventArgs e)
    {
        if (!ReferenceEquals(e.OriginalSource,MatrixDynamicsSection)) return;
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(() =>
        {
            if (MatrixDynamicsSection.IsExpanded && MatrixDynamicsSection.IsVisible)
                MatrixDynamicsSection.BringIntoView(new Rect(0,0,MatrixDynamicsSection.ActualWidth,Math.Min(320,MatrixDynamicsSection.ActualHeight)));
        }));
    }
    private Point? down;
    private Point? curveDown;
    private object? curveSender;
    private void CurveDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    { curveSender=sender; curveDown=e.GetPosition((System.Windows.IInputElement)sender); }
    private void CurveClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (sender is OxyPlot.Wpf.PlotView plot && ReferenceEquals(curveSender,sender) && curveDown is { } start && (e.GetPosition(plot)-start).Length<=4 && DataContext is MainWindowViewModel { IsBusy:false } vm && plot.Model?.Axes.FirstOrDefault(a => a.Position == AxisPosition.Bottom) is { } axis)
            vm.SetPolyCursor(axis.InverseTransform(e.GetPosition(plot).X));
        curveDown=null; curveSender=null;
    }
    private void PoleDown(object sender, System.Windows.Input.MouseButtonEventArgs e) => down = e.GetPosition(StabilityPlot);
    internal string? Hit(Point point)
    {
        if (DataContext is not MainWindowViewModel vm) return null;
        return PolePlotInteraction.Hit(StabilityPlot, point, vm.PolyCandidates);
    }
    private void PoleUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        var point = e.GetPosition(StabilityPlot);
        if (TogglePoleAt(down, point)) e.Handled=true;
        down = null;
    }
    internal bool TogglePoleAt(Point? start, Point point)
    {
        if (!PolePlotInteraction.Click(start, point) || DataContext is not MainWindowViewModel { IsBusy: false } vm || Hit(point) is not { } key) return false;
        vm.TogglePolyreferencePole(key); return true;
    }
}
