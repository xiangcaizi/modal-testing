using System.Windows;
using System.Windows.Controls;
using ModalTesting.Desktop.ViewModels;

namespace ModalTesting.Desktop.Views;
public partial class FrequencyWorkspaceView : UserControl
{
    public FrequencyWorkspaceView() => InitializeComponent();
    private void Prepare_Click(object sender, RoutedEventArgs e)
    { if (DataContext is MainWindowViewModel model) Prepare(model, Window.GetWindow(this)); }
    internal static void Prepare(MainWindowViewModel model, Window? owner) => model.PrepareFrequencyWorkspace(message =>
        MessageBox.Show(owner, message, "重新准备频响分析", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes);
    private void Modal_Click(object sender, RoutedEventArgs e) { if (DataContext is MainWindowViewModel model) model.EnterModalFromFrequency(); }
    private void PostProcess_Click(object sender, RoutedEventArgs e) { if (DataContext is MainWindowViewModel model) model.SelectedTab = 10; }
}
