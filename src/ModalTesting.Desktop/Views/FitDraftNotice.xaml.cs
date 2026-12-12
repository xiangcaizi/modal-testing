using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace ModalTesting.Desktop.Views;

public partial class FitDraftNotice : UserControl
{
    public FitDraftNotice() => InitializeComponent();
    public static readonly DependencyProperty MessageProperty = DependencyProperty.Register(nameof(Message), typeof(string), typeof(FitDraftNotice), new PropertyMetadata(""));
    public static readonly DependencyProperty RestoreCommandProperty = DependencyProperty.Register(nameof(RestoreCommand), typeof(ICommand), typeof(FitDraftNotice));
    public string Message { get => (string)GetValue(MessageProperty); set => SetValue(MessageProperty, value); }
    public ICommand? RestoreCommand { get => (ICommand?)GetValue(RestoreCommandProperty); set => SetValue(RestoreCommandProperty, value); }
}
