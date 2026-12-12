using System.Windows;
using System.Windows.Controls;
namespace ModalTesting.Desktop.Views;
public partial class CandidateDampingRange : UserControl
{
    public CandidateDampingRange() => InitializeComponent();
    public static readonly DependencyProperty MinimumTextProperty = DependencyProperty.Register(nameof(MinimumText), typeof(string), typeof(CandidateDampingRange), new FrameworkPropertyMetadata("0", FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));
    public static readonly DependencyProperty MaximumTextProperty = DependencyProperty.Register(nameof(MaximumText), typeof(string), typeof(CandidateDampingRange), new FrameworkPropertyMetadata("20", FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));
    public string MinimumText { get => (string)GetValue(MinimumTextProperty); set => SetValue(MinimumTextProperty, value); }
    public string MaximumText { get => (string)GetValue(MaximumTextProperty); set => SetValue(MaximumTextProperty, value); }
}
