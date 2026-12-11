using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ModalTesting.Core.Signals;
using ModalTesting.Desktop.ViewModels;

namespace ModalTesting.Desktop.Views;

public partial class SignalSetupWindow : Window
{
    private readonly SignalSetupEditorModel editor;
    private bool showApplyValidation;
    private DispatcherOperation? errorFocusOperation;
    public SignalSetupWindow(SignalSetupEditorModel editor)
    {
        InitializeComponent(); this.editor = editor; DataContext = editor;
        editor.PropertyChanged += Editor_PropertyChanged;
        Closed += (_, _) => { editor.PropertyChanged -= Editor_PropertyChanged; errorFocusOperation?.Abort(); };
    }
    public SignalSetup? Result { get; private set; }
    public SignalSensorCatalog? CatalogResult { get; private set; }
    private void Editor_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        // Refresh has finished validating every channel before publishing this summary.
        if (showApplyValidation && e.PropertyName == nameof(SignalSetupEditorModel.ValidationSummary))
            RefreshApplyValidation();
    }
    private void RefreshApplyValidation()
    {
        var invalid = editor.Channels.FirstOrDefault(channel => channel.HasErrors);
        showApplyValidation = invalid is not null;
        if (invalid is null) { ValidationMessage.Text = ""; return; }
        var name = string.IsNullOrWhiteSpace(invalid.Name) ? $"通道 {editor.Channels.IndexOf(invalid) + 1}" : invalid.Name;
        ValidationMessage.Text = $"{name}：{invalid.ErrorSummary}";
    }
    private void ChannelGrid_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    { EnsureSelectedRowVisible(); }
    private void EnsureSelectedRowVisible() => Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ContextIdle, new Action(() =>
    {
        if (ChannelGrid.SelectedItem is not { } item) return;
        ChannelGrid.UpdateLayout(); ChannelGrid.ScrollIntoView(item); ChannelGrid.UpdateLayout();
        if (FindScrollViewer(ChannelGrid) is { } scroll)
            scroll.ScrollToVerticalOffset(ChannelGrid.Items.IndexOf(item));
        ChannelGrid.UpdateLayout();
    }));
    private static System.Windows.Controls.ScrollViewer? FindScrollViewer(DependencyObject root)
    {
        for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
            if (child is System.Windows.Controls.ScrollViewer scroll) return scroll;
            if (FindScrollViewer(child) is { } nested) return nested;
        }
        return null;
    }
    private void AddChannel_Click(object sender, RoutedEventArgs e) => RunEdit(() => ((SignalSetupEditorModel)DataContext).AddChannel());
    private void RemoveChannel_Click(object sender, RoutedEventArgs e) => RunEdit(() => ((SignalSetupEditorModel)DataContext).RemoveChannel());
    private void MoveUp_Click(object sender, RoutedEventArgs e) => ((SignalSetupEditorModel)DataContext).MoveChannel(-1);
    private void MoveDown_Click(object sender, RoutedEventArgs e) => ((SignalSetupEditorModel)DataContext).MoveChannel(1);
    private void ReplaceSensor_Click(object sender, RoutedEventArgs e)
    { RunEdit(() => ((SignalSetupEditorModel)DataContext).NewSensor()); SensorName.Focus(); }
    private void DetachSensor_Click(object sender, RoutedEventArgs e) => RunEdit(() => ((SignalSetupEditorModel)DataContext).DetachSensor());
    private void BindSensor_Click(object sender, RoutedEventArgs e) => RunEdit(() => ((SignalSetupEditorModel)DataContext).BindSelectedSensor());
    private void MoveSensor_Click(object sender, RoutedEventArgs e) => RunEdit(() => ((SignalSetupEditorModel)DataContext).BindSelectedSensor(true));
    private void AddComponent_Click(object sender, RoutedEventArgs e) => RunEdit(() => ((SignalSetupEditorModel)DataContext).AddSensorComponent());
    private void RunEdit(Action action)
    {
        showApplyValidation = false;
        try { action(); ValidationMessage.Text = ""; DetailTabs.SelectedIndex = 0; }
        catch (Exception error) when (error is ArgumentException or OverflowException) { ValidationMessage.Text = error.Message; }
    }
    private void EditorBody_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        var compact = e.NewSize.Width < 920;
        var shortWindow = compact && e.NewSize.Height < 380;
        OverviewPanel.Visibility = shortWindow ? Visibility.Collapsed : Visibility.Visible;
        CompactChannelActions.Visibility = shortWindow ? Visibility.Visible : Visibility.Collapsed;
        EditorBody.ColumnDefinitions[1].Width = new GridLength(compact ? 0 : 16);
        EditorBody.ColumnDefinitions[2].Width = new GridLength(compact ? 0 : 400);
        EditorBody.RowDefinitions[0].Height = shortWindow ? new GridLength(0) : compact ? new GridLength(Math.Clamp(e.NewSize.Height * .35, 150, 210)) : new GridLength(1, GridUnitType.Star);
        EditorBody.RowDefinitions[1].Height = new GridLength(compact && !shortWindow ? 12 : 0);
        EditorBody.RowDefinitions[2].Height = compact ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        System.Windows.Controls.Grid.SetColumnSpan(OverviewPanel, compact ? 3 : 1);
        System.Windows.Controls.Grid.SetColumn(DetailTabs, compact ? 0 : 2);
        System.Windows.Controls.Grid.SetRow(DetailTabs, compact ? 2 : 0);
        System.Windows.Controls.Grid.SetColumnSpan(DetailTabs, compact ? 3 : 1);
        EnsureSelectedRowVisible();
    }
    private void Apply_Click(object sender, RoutedEventArgs e)
    {
        var editor = (SignalSetupEditorModel)DataContext;
        try { Result = editor.Snapshot(); CatalogResult = editor.SnapshotCatalog(); DialogResult = true; }
        catch (Exception error) when (error is ArgumentException or OverflowException)
        {
            ValidationMessage.Text = error.Message; DetailTabs.SelectedIndex = 0;
            showApplyValidation = editor.Channels.Any(channel => channel.HasErrors);
            if (showApplyValidation) RefreshApplyValidation();
            ChannelGrid.ScrollIntoView(editor.SelectedChannel);
            FocusInvalidField(editor.SelectedChannel);
        }
    }
    private void FocusInvalidField(SignalChannelSetupDraft channel)
    {
        errorFocusOperation?.Abort();
        var property = channel.FirstErrorProperty;
        if (property is null) return;
        // Tab content must be visible and rebound before it can accept focus.
        errorFocusOperation = Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            errorFocusOperation = null;
            if (!IsLoaded || !ReferenceEquals(DataContext, editor) || !ReferenceEquals(editor.SelectedChannel, channel) ||
                DetailTabs.SelectedIndex != 0 || channel.FirstErrorProperty != property) return;
            DetailTabs.UpdateLayout();
            var control = property switch
            {
                nameof(SignalChannelSetupDraft.Name) => (FrameworkElement)ChannelName,
                nameof(SignalChannelSetupDraft.Point) => ChannelPoint,
                nameof(SignalChannelSetupDraft.PhysicalChannel) => PhysicalInput,
                nameof(SignalChannelSetupDraft.Coupling) => InputCouplingSelector,
                nameof(SignalChannelSetupDraft.ExcitationAmps) => ExcitationSelector,
                nameof(SignalChannelSetupDraft.SensorName) => SensorName,
                nameof(SignalChannelSetupDraft.Component) => ComponentName,
                nameof(SignalChannelSetupDraft.SensorModel) => SensorModel,
                nameof(SignalChannelSetupDraft.SensorSerial) => SensorSerial,
                nameof(SignalChannelSetupDraft.Calibration) => SensitivityValue,
                _ => ChannelName
            };
            control.Focus(); BringFieldIntoView(control);
        }));
    }
    private static void BringFieldIntoView(FrameworkElement control)
    {
        // Include the field label and its inline error, not only the input border.
        FrameworkElement host = control.Parent is Grid grid ? grid : control;
        if (host.Parent is not Panel panel) { control.BringIntoView(); return; }
        var index = panel.Children.IndexOf(host);
        var bounds = host.TransformToAncestor(panel).TransformBounds(new Rect(host.RenderSize));
        if (index > 0 && panel.Children[index - 1] is TextBlock label)
            bounds.Union(label.TransformToAncestor(panel).TransformBounds(new Rect(label.RenderSize)));
        if (index + 1 < panel.Children.Count && panel.Children[index + 1] is ItemsControl errors)
            bounds.Union(errors.TransformToAncestor(panel).TransformBounds(new Rect(errors.RenderSize)));
        panel.BringIntoView(bounds);
    }
}
