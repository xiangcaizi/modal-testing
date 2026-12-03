using System.Windows.Controls;
using System.Windows.Threading;
namespace ModalTesting.Desktop.Views;
public partial class SharedModalView : UserControl
{
    public SharedModalView() => InitializeComponent();
    private void WorkflowChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!ReferenceEquals(e.Source, WorkflowTabs) && !ReferenceEquals(e.Source, MethodSelector)) return;
        // A new step or method has different content; candidate/result selectors must keep their scroll position.
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => CommonContent.ScrollToTop()));
    }
}
