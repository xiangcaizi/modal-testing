using System.Data;
using System.Windows.Controls;

namespace ModalTesting.Desktop.Views;
public partial class FrfMatrixPanel : UserControl
{
    public FrfMatrixPanel() => InitializeComponent();
    private void MatrixColumn(object sender, DataGridAutoGeneratingColumnEventArgs e)
    {
        if (((DataGrid)sender).ItemsSource is DataView view) e.Column.Header = view.Table!.Columns[e.PropertyName]!.Caption;
    }
}
