using System.Windows;
using ModalTesting.Core.Signals;
using ModalTesting.Desktop.ViewModels;

namespace ModalTesting.Desktop.Views;

public partial class SignalSetupWindow : Window
{
    public SignalSetupWindow(SignalSetupEditorModel editor) { InitializeComponent(); DataContext = editor; }
    public SignalSetup? Result { get; private set; }
    private void ReplaceSensor_Click(object sender, RoutedEventArgs e)
    { ((SignalSetupEditorModel)DataContext).SelectedChannel.ReplaceSensor(); SensorName.Focus(); }
    private void Apply_Click(object sender, RoutedEventArgs e)
    {
        try { Result = ((SignalSetupEditorModel)DataContext).Snapshot(); DialogResult = true; }
        catch (Exception error) when (error is ArgumentException or OverflowException)
        { ValidationMessage.Text = error.Message; }
    }
}
