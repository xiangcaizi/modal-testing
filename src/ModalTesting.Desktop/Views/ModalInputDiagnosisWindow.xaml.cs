using System.Windows;
using ModalTesting.Desktop.ViewModels;

namespace ModalTesting.Desktop.Views;
public partial class ModalInputDiagnosisWindow : Window
{
    private readonly MainWindowViewModel model;
    public ModalInputDiagnosisWindow(MainWindowViewModel model, CandidateNextStep? section = null)
    {
        InitializeComponent(); this.model = model; DataContext = model;
        Loaded += (_, _) => Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(() =>
        {
            var heading = section switch { CandidateNextStep.Coverage => CoverageHeading, CandidateNextStep.Resolution => ResolutionHeading,
                CandidateNextStep.Noise => NoiseHeading, _ => null };
            if (heading is null) return;
            DiagnosisScroll.UpdateLayout();
            DiagnosisScroll.ScrollToVerticalOffset(DiagnosisScroll.VerticalOffset + heading.TransformToAncestor(DiagnosisScroll).Transform(new Point()).Y);
            heading.Focus();
        }));
        Closing += (_, e) => { if (model.IsBusy) e.Cancel = true; };
        Closed += (_, _) => DataContext = null;
    }
    private void ApplyBand(object sender, RoutedEventArgs e) { if (model.ApplyModalInputBand()) Close(); }
    private async void PrepareFiner(object sender, RoutedEventArgs e)
    {
        if (await model.ReturnModalInputSourceAsync(true, message => MessageBox.Show(this, message, "替换 H1 草稿", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)) Close();
    }
    private async void ReturnSource(object sender, RoutedEventArgs e) { if (await model.ReturnModalInputSourceAsync(false)) Close(); }
    private void CloseWindow(object sender, RoutedEventArgs e) => Close();
    private void CancelRead(object sender, RoutedEventArgs e) => model.CancelProjectOperation();
}
