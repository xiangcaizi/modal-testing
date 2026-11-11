using System.Windows.Controls;
namespace ModalTesting.Desktop.Views;
public partial class AdvancedSharedPanel : UserControl
{
    public AdvancedSharedPanel() => InitializeComponent();
    private System.Windows.Point? poleDown;
    private void PoleDown(object sender, System.Windows.Input.MouseButtonEventArgs e) => poleDown=e.GetPosition(StabilityPlot);
    private void PoleUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        var position=e.GetPosition(StabilityPlot);
        if (poleDown is { } start && (position-start).Length<=4 && DataContext is ModalTesting.Desktop.ViewModels.MainWindowViewModel { IsBusy:false } vm && PolePlotInteraction.Hit(StabilityPlot,position,vm.SharedAdvancedRows) is { } key)
        { vm.SelectPole(key,true); Candidates.ScrollIntoView(vm.SharedCandidate); e.Handled=true; }
        poleDown=null;
    }
}
