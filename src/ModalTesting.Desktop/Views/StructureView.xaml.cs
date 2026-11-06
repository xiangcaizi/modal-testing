using System.Windows;
using System.Windows.Controls;
using ModalTesting.Desktop.ViewModels;

namespace ModalTesting.Desktop.Views;
public partial class StructureView : UserControl
{
    public StructureView()
    {
        InitializeComponent();
        Loaded += (_, _) => UpdateActive();
        IsVisibleChanged += (_, _) => UpdateActive();
        Unloaded += (_, _) => (DataContext as MainWindowViewModel)?.SetStructureViewActive(false);
        DataContextChanged += (_, e) => { (e.OldValue as MainWindowViewModel)?.SetStructureViewActive(false); UpdateActive(); };
    }
    private void UpdateActive() => (DataContext as MainWindowViewModel)?.SetStructureViewActive(IsLoaded && IsVisible);
}
