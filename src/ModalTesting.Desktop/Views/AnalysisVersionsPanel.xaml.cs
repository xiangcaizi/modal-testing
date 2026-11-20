using System.Windows;
using System.Windows.Controls;
using ModalTesting.Desktop.ViewModels;
namespace ModalTesting.Desktop.Views;
public partial class AnalysisVersionsPanel : UserControl
{
    public AnalysisVersionsPanel() => InitializeComponent();
    public static readonly DependencyProperty SingleResponseProperty = DependencyProperty.Register(nameof(SingleResponse), typeof(bool), typeof(AnalysisVersionsPanel), new PropertyMetadata(false));
    public bool SingleResponse { get => (bool)GetValue(SingleResponseProperty); set => SetValue(SingleResponseProperty, value); }
    private void OpenVersions_Click(object sender, RoutedEventArgs e) => OpenVersions();
    public void OpenVersions()
    {
        if (DataContext is MainWindowViewModel { IsBusy: false } vm)
            new AnalysisVersionsWindow(vm, SingleResponse) { Owner = Window.GetWindow(this) }.ShowDialog();
    }
}
