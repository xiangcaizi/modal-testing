using System.Windows;
using ModalTesting.Desktop.ViewModels;

namespace ModalTesting.Desktop.Views;
public partial class SingleCandidateInspectorWindow : Window
{
    public SingleCandidateInspectorWindow(MainWindowViewModel model)
    {
        InitializeComponent(); DataContext = model;
        void Reveal() => Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(() =>
        { if (IsVisible && ChainGrid.SelectedItem is { } row) ChainGrid.ScrollIntoView(row); }));
        Loaded += (_, _) => Reveal(); ChainGrid.SelectionChanged += (_, _) => Reveal(); ChainGrid.SizeChanged += (_, _) => Reveal();
        Closed += (_, _) => { LocalPlot.Model = null; TrendPlot.Model = null; DataContext = null; };
    }
    private void CloseWindow(object sender, RoutedEventArgs e) => Close();
    private void ResetPlot(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: OxyPlot.PlotModel plot })
        { plot.ResetAllAxes(); plot.InvalidatePlot(false); }
    }
    private void ComparePolicies(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel { IsBusy: false, AdvancedModal: { } scan, AdvancedCandidate: { } candidate })
            new SinglePolicyAuditWindow(new(scan, candidate.Pole.Key)) { Owner = this }.ShowDialog();
    }
}
