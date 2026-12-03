using System.Windows.Controls;
using System.Windows;
using System.Windows.Threading;
using System.ComponentModel;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
namespace ModalTesting.Desktop.Views;
public partial class CommonCurrentPanel : UserControl
{
    private MainWindowViewModel? observed;
    private ModalComparisonWindow? comparison;
    public CommonCurrentPanel()
    {
        InitializeComponent();
        ResultTableFocus.Enable(Parameters);
        ResultTableFocus.Enable(Errors);
        ResultTableSort.Enable(Parameters);
        ResultTableSort.Enable(Components);
        ResultTableSort.Enable(Errors);
        ResultTableCopy.Enable(Parameters, text => CopyStatus.Text = text);
        ResultTableCopy.Enable(Components, text => ComponentsCopyStatus.Text = text);
        ResultTableCopy.Enable(Errors, text => ErrorsCopyStatus.Text = text);
        Loaded += (_, _) => Observe();
        Unloaded += (_, _) => { if (observed is not null) observed.PropertyChanged -= SourceChanged; observed = null; };
        DataContextChanged += (_, _) => Observe();
        IsVisibleChanged += (_, _) => { if (IsVisible) FollowResultsRequest(); };
    }
    private void Observe()
    {
        if (observed is not null) observed.PropertyChanged -= SourceChanged;
        observed = DataContext as MainWindowViewModel;
        if (observed is not null) observed.PropertyChanged += SourceChanged;
        UpdateColumns();
        FollowCurrentMode();
        FollowCurrentChannel();
        FollowResultsRequest();
    }
    private void SourceChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainWindowViewModel.CommonHasMass) or nameof(MainWindowViewModel.CommonModes)) { UpdateColumns(); CopyStatus.Text = ""; }
        if (e.PropertyName == nameof(MainWindowViewModel.CommonMode)) FollowCurrentMode();
        if (e.PropertyName == nameof(MainWindowViewModel.CommonChannel)) FollowCurrentChannel();
        if (e.PropertyName == nameof(MainWindowViewModel.CommonModalResultsRequested)) FollowResultsRequest();
    }
    private void FollowResultsRequest()
    {
        if (!IsLoaded || !IsVisible || observed?.ConsumeCommonModalResultsRequest() != true) return;
        ResultTabs.SelectedIndex = 0;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            if (IsVisible) BringIntoView(new Rect(0, 0, ActualWidth, Math.Min(320, ActualHeight)));
        }));
    }
    private void UpdateColumns()
    {
        var visibility = observed?.CommonHasMass == true ? Visibility.Visible : Visibility.Collapsed;
        foreach (var column in new[] { MassColumn, DampingColumn, StiffnessColumn, ReferenceColumn }) column.Visibility = visibility;
        var realShape = observed?.CommonHasMass == true;
        ShapeRealColumn.Header = realShape ? "振型分量 φ" : "振型实部 φ";
        foreach (var column in new[] { ShapeImaginaryColumn, ShapeMagnitudeColumn, ShapePhaseColumn })
            column.Visibility = realShape ? Visibility.Collapsed : Visibility.Visible;
    }
    private void ParameterCellChanged(object? sender, EventArgs e)
    {
        if (DataContext is MainWindowViewModel vm && Parameters.CurrentCell.Item is CommonModalParameter mode) vm.CommonMode = mode;
    }
    private void FollowCurrentMode() => ResultTableFocus.Follow(Parameters, observed?.CommonMode);
    private void ErrorCellChanged(object? sender, EventArgs e)
    {
        if (DataContext is MainWindowViewModel vm && Errors.CurrentCell.Item is CommonModalChannel channel) vm.CommonChannel = channel;
    }
    private void FollowCurrentChannel() => ResultTableFocus.Follow(Errors, observed?.CommonChannel);
    private void OpenComparisonWindow(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel { HasCommonCurrent: true } vm) return;
        if (comparison is not null) { comparison.ShowForReview(); return; }
        comparison = new(new CommonComparisonModel(vm)) { Owner = Window.GetWindow(this) };
        comparison.Closed += (_, _) => comparison = null;
        comparison.Show();
    }
    private void ResultPageChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!ReferenceEquals(e.OriginalSource, ResultTabs)) return;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            if (IsVisible) BringIntoView(new Rect(0, 0, ActualWidth, Math.Min(250, ActualHeight)));
        }));
    }
}
