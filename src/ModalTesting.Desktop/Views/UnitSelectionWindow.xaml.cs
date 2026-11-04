using System.Windows;
using System.Windows.Controls;
using ModalTesting.Core.Units;

namespace ModalTesting.Desktop.Views;

public partial class UnitSelectionWindow : Window
{
    public UnitSelectionWindow(string fileName)
    {
        InitializeComponent();
        FileLabel.Text = fileName;
        UnitPicker.ItemsSource = FrfUnit.All;
    }

    public FrfUnit? SelectedUnit => UnitPicker.SelectedItem as FrfUnit;
    private void UnitPicker_SelectionChanged(object sender, SelectionChangedEventArgs e) => ConfirmButton.IsEnabled = SelectedUnit is not null;
    private void Confirm_Click(object sender, RoutedEventArgs e) { if (SelectedUnit is not null) DialogResult = true; }
}
