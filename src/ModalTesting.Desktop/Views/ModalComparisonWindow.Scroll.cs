using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace ModalTesting.Desktop.Views;

public partial class ModalComparisonWindow
{
    private (string Fingerprint, double MinimumHz, double MaximumHz)? scrollInput;
    private (Guid Channel, double Fraction)? scrollAnchor;
    private bool scrollRestoreQueued;

    private void ViewerScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (!IsLoaded || scrollRestoreQueued || !ReferenceEquals(e.OriginalSource, PlotViewport)) return;
        if (e.ExtentHeightChange != 0 || e.ExtentWidthChange != 0 || e.ViewportHeightChange != 0 || e.ViewportWidthChange != 0)
        {
            QueueScrollRestore(); return;
        }
        if (e.VerticalChange == 0) return;
        for (var i = 0; i < Model.Cards.Count; i++)
        {
            if (PlotCards.ItemContainerGenerator.ContainerFromIndex(i) is not FrameworkElement card || card.ActualHeight <= 0) continue;
            var top = card.TranslatePoint(new Point(), PlotViewport).Y;
            if (top + card.ActualHeight <= .5) continue;
            scrollAnchor = (Model.Cards[i].Channel.Definition.Id, Math.Clamp(-top / card.ActualHeight, 0, 1));
            return;
        }
    }

    private void QueueScrollRestore()
    {
        if (scrollRestoreQueued || PlotViewport is null) return;
        scrollRestoreQueued = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            try
            {
                if (!IsLoaded || !ReferenceEquals(DataContext, Model)) return;
                PlotCards.UpdateLayout();
                var offset = 0d;
                if (scrollAnchor is { } anchor)
                {
                    var index = Model.Cards.ToList().FindIndex(c => c.Channel.Definition.Id == anchor.Channel);
                    if (index >= 0 && PlotCards.ItemContainerGenerator.ContainerFromIndex(index) is FrameworkElement card)
                        offset = card.TranslatePoint(new Point(), PlotCards).Y + anchor.Fraction * card.ActualHeight;
                }
                // Keep the same channel through reflow; a fully visible layout may clamp this to zero.
                PlotViewport.ScrollToVerticalOffset(offset);
                PlotViewport.UpdateLayout();
            }
            finally { scrollRestoreQueued = false; }
        }));
    }
}
