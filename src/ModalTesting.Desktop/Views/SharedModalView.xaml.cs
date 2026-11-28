using System.Windows.Controls;
using System.Windows.Threading;
namespace ModalTesting.Desktop.Views;
public partial class SharedModalView : UserControl
{
    public SharedModalView() => InitializeComponent();
    private void WorkflowChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!ReferenceEquals(e.Source, WorkflowTabs)) return;
        // Content changes after the tab selection; never carry an unrelated step's scroll offset into it.
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => CommonContent.ScrollToTop()));
    }
}
