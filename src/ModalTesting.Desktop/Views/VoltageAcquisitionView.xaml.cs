using System.Windows.Controls;

namespace ModalTesting.Desktop.Views;

public partial class VoltageAcquisitionView : UserControl
{
    public VoltageAcquisitionView() => InitializeComponent();
    private void Capture_Click(object sender, System.Windows.RoutedEventArgs e)
    { if (DataContext is ViewModels.MainWindowViewModel model) model.SelectedTab = 9; }
}
