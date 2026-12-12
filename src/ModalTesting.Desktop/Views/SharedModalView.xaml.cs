using System.Windows;
using System.Windows.Controls;
using ModalTesting.Desktop.ViewModels;
using System.Windows.Threading;
namespace ModalTesting.Desktop.Views;
public partial class SharedModalView : UserControl
{
    private void LocalBounds_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm || vm.CreateLocalBoundsEditor(true) is not { } editor) return;
        var window = new LocalModalBoundsWindow(editor) { Owner = Window.GetWindow(this) };
        if (window.ShowDialog() == true) vm.ApplyLocalBounds(editor, true);
    }
    private void ResetLocalBounds_Click(object sender, RoutedEventArgs e)
    { if (DataContext is MainWindowViewModel vm) vm.ResetLocalBounds(true); }
    public SharedModalView() => InitializeComponent();
    private void WorkflowChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!ReferenceEquals(e.Source, WorkflowTabs) && !ReferenceEquals(e.Source, MethodSelector)) return;
        // A new step or method has different content; candidate/result selectors must keep their scroll position.
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => CommonContent.ScrollToTop()));
    }
}
