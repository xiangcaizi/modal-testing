using System.Windows;
using ModalTesting.Desktop.ViewModels;

namespace ModalTesting.Desktop.Views;

public partial class SingleDuplicateReviewWindow : Window
{
    public SingleDuplicateReviewWindow(MainWindowViewModel owner)
    {
        InitializeComponent();DataContext=new SingleDuplicateReviewModel(owner);
        Loaded+=(_,_)=>PairSelector.Focus();
        Closed+=(_,_)=>{(DataContext as SingleDuplicateReviewModel)?.Dispose();AmplitudePlot.Model=null;ResidualPlot.Model=null;DataContext=null;};
    }
    private void CloseWindow(object sender,RoutedEventArgs e)=>Close();
}
