using System.Globalization;
using System.Windows.Controls;
using System.Windows.Data;

namespace ModalTesting.Desktop.Views;

public sealed class CurrentModalRowConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture) =>
        values.Length == 2 && values[1] is DataGridCellInfo { IsValid: true } cell && Equals(values[0], cell.Item);

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
