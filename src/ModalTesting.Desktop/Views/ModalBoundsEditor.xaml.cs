using System.Windows;
using System.Windows.Controls;
using ModalTesting.Desktop.ViewModels;
namespace ModalTesting.Desktop.Views;
public partial class ModalBoundsEditor : UserControl
{
    public ModalBoundsEditor()=>InitializeComponent();
    public static readonly DependencyProperty RowsProperty=DependencyProperty.Register(nameof(Rows),typeof(IReadOnlyList<RealModalBoundRow>),typeof(ModalBoundsEditor));
    public IReadOnlyList<RealModalBoundRow>? Rows {get=>(IReadOnlyList<RealModalBoundRow>?)GetValue(RowsProperty);set=>SetValue(RowsProperty,value);}
}
