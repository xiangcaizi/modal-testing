using System.Windows.Controls;
using System.Windows;
using System.Windows.Threading;
namespace ModalTesting.Desktop.Views;
public partial class CommonCurrentPanel : UserControl
{
    public CommonCurrentPanel() => InitializeComponent();
    private void ResultPageChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!ReferenceEquals(e.OriginalSource, ResultTabs)) return;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            if (IsVisible) BringIntoView(new Rect(0, 0, ActualWidth, Math.Min(250, ActualHeight)));
        }));
    }
}
