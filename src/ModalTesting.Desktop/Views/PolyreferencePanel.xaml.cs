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
        var x = StabilityPlot.Model?.Axes.FirstOrDefault(a => a.Position == AxisPosition.Bottom);
        var y = StabilityPlot.Model?.Axes.FirstOrDefault(a => a.Position == AxisPosition.Left);
        if (x is null || y is null) return null;
        var nearest = vm.PolyCandidates.Select(r => (Row: r, Distance: Math.Pow(x.Transform(r.Pole.FrequencyHz) - point.X, 2) + Math.Pow(y.Transform(r.Pole.Degree) - point.Y, 2))).OrderBy(v => v.Distance).FirstOrDefault();
        return nearest.Row is not null && nearest.Distance <= 144 ? nearest.Row.Pole.Key : null;
    }
    private void PoleUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        var point = e.GetPosition(StabilityPlot);
        if (down is { } start && (point - start).Length <= 4 && DataContext is MainWindowViewModel { IsBusy: false } vm && Hit(point) is { } key)
        { vm.SelectPolyreferencePole(key); Candidates.ScrollIntoView(vm.PolyCandidate); e.Handled = true; }
        down = null;
    }
}
