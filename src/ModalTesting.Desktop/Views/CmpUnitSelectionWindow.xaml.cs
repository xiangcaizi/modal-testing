using System.Windows;
using ModalTesting.Core.Units;

namespace ModalTesting.Desktop.Views;

public partial class CmpUnitSelectionWindow : Window
{
    public CmpUnitSelectionWindow(string fileName)
    {
        InitializeComponent();
        FileLabel.Text = fileName;
    }

    public CmpUnitSystem? SelectedUnit => MetricOption.IsChecked == true ? CmpUnitSystem.Metric
        : ImperialOption.IsChecked == true ? CmpUnitSystem.Imperial : null;
    private void UnitOption_Checked(object sender, RoutedEventArgs e)
    {
        if (ConfirmButton is not null) ConfirmButton.IsEnabled = SelectedUnit is not null;
    }
    private void Confirm_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedUnit is not null) DialogResult = true;
    }
}
