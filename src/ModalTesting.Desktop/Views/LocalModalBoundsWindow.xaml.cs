using System.Windows;
using ModalTesting.Desktop.ViewModels;

namespace ModalTesting.Desktop.Views;

public partial class LocalModalBoundsWindow : Window
{
    public LocalModalBoundsWindow(LocalModalBoundsModel model) { InitializeComponent(); DataContext = model; }
    private void Reset_Click(object sender, RoutedEventArgs e) => ((LocalModalBoundsModel)DataContext).Reset();
    private void Apply_Click(object sender, RoutedEventArgs e)
    { if (((LocalModalBoundsModel)DataContext).CanApply) DialogResult = true; }
}
