using System.Windows.Controls;

namespace ModalTesting.Desktop.Views;

public partial class AcquisitionView : UserControl
{
    public AcquisitionView() => InitializeComponent();
    private void Capture_Click(object sender, System.Windows.RoutedEventArgs e)
    { if (DataContext is ViewModels.MainWindowViewModel model) model.SelectedTab = 9; }
    private void Analysis_Click(object sender, System.Windows.RoutedEventArgs e)
    { if (DataContext is ViewModels.MainWindowViewModel model) model.SelectedTab = 10; }
}
