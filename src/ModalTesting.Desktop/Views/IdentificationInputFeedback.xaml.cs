using System.Windows;
using System.Windows.Controls;

namespace ModalTesting.Desktop.Views;

public partial class IdentificationInputFeedback : UserControl
{
    public IdentificationInputFeedback() => InitializeComponent();
    public static readonly DependencyProperty MessageProperty = DependencyProperty.Register(nameof(Message), typeof(string), typeof(IdentificationInputFeedback), new PropertyMetadata(""));
    public static readonly DependencyProperty IsBlockingProperty = DependencyProperty.Register(nameof(IsBlocking), typeof(bool), typeof(IdentificationInputFeedback), new PropertyMetadata(true));
    public string Message { get => (string)GetValue(MessageProperty); set => SetValue(MessageProperty, value); }
    public bool IsBlocking { get => (bool)GetValue(IsBlockingProperty); set => SetValue(IsBlockingProperty, value); }
}
