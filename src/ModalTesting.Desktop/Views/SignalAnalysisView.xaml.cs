using System.IO;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Win32;
using ModalTesting.Desktop.ViewModels;
using OxyPlot;
using OxyPlot.Axes;
using OxyPlot.Annotations;

namespace ModalTesting.Desktop.Views;
public partial class SignalAnalysisView : UserControl
{
    private void SetBackground_Click(object sender, RoutedEventArgs e) => (DataContext as MainWindowViewModel)?.SetBackgroundReference();
    private void ClearBackground_Click(object sender, RoutedEventArgs e) => (DataContext as MainWindowViewModel)?.ClearBackgroundReference();
    private async void LoadBackground_Click(object sender, RoutedEventArgs e)
    { if (DataContext is MainWindowViewModel model) await model.LoadBackgroundReferenceAsync(); }
    private void Transfer_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel model) return;
        model.OpenFrequencyForCurrentRecord();
    }
    private void PlotViewChanged(object sender, System.Windows.Input.MouseEventArgs e)
    { var model = observed; Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => model?.RememberSignalViewChange())); }
    private void AddSignalToProject_Click(object sender, RoutedEventArgs e)
    { if (DataContext is MainWindowViewModel model) model.AddCurrentSignalToProject(); }
    private readonly DispatcherTimer viewportTimer = new() { Interval = TimeSpan.FromMilliseconds(140) };
    private MainWindowViewModel? observed;
    private Axis? observedAxis;
    private PlotModel? observedPlot;
    private RectangleAnnotation? drag;
    private double dragStart;
    private Point dragScreen;
    private bool? parametersExpanded;
    private bool recordDetailsExpanded;
    private double parameterWidth = 244;
    private int plotLayout = -1;
    public SignalAnalysisView()
    {
        InitializeComponent();
        ResultTableSort.Enable(StatisticsTable); ResultTableSort.Enable(QualityTable);
        ResultTableCopy.Enable(StatisticsTable, text => StatisticsCopyStatus.Text = text);
        ResultTableCopy.Enable(QualityTable, text => QualityCopyStatus.Text = text);
        viewportTimer.Tick += async (_, _) =>
        {
            viewportTimer.Stop();
            if (observed is { CanInspectSignal: true } model && observedAxis is { } axis && TimePlot.ActualWidth > 0)
                await model.RefreshSignalViewportAsync(axis.ActualMinimum, axis.ActualMaximum, (int)TimePlot.ActualWidth);
        };
        DataContextChanged += (_, _) => Observe(DataContext as MainWindowViewModel);
        Loaded += (_, _) => Observe(DataContext as MainWindowViewModel);
        Unloaded += (_, _) => Observe(null);
        TimePlot.SizeChanged += (_, _) => ScheduleViewport();
    }
    private void Workbench_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (PageSubtitle is not null) PageSubtitle.Visibility = ActualHeight < 600 ? Visibility.Collapsed : Visibility.Visible;
        UpdateParameters();
    }
    private void ParametersToggle_Click(object sender, RoutedEventArgs e)
    {
        parametersExpanded = SettingsPane.Visibility != Visibility.Visible;
        UpdateParameters();
    }
    private void RecordDetailsToggle_Click(object sender, RoutedEventArgs e)
    {
        recordDetailsExpanded = !recordDetailsExpanded;
        UpdateRecordDetails();
    }
    private void UpdateRecordDetails()
    {
        var needsAttention = observed is { IsSignalWorkspaceReadOnly: true } or { HasError: true }
            or { IsSignalInterrupted: true } or { HasPendingSignalRecipe: true };
        var show = recordDetailsExpanded || needsAttention;
        RecordDetailsPanel.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        RecordDetailsToggle.Content = show ? "收起详情" : "记录详情";
        RecordDetailsToggle.IsEnabled = !needsAttention;
    }
    private void UpdateParameters()
    {
        if (SettingsPane is null || ParametersToggle is null) return;
        var show = parametersExpanded ?? ActualWidth >= 950;
        SettingsPane.Visibility = SettingsSplitter.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        SettingsColumn.MinWidth = show ? 220 : 0;
        SettingsColumn.MaxWidth = show ? Math.Max(220, Math.Min(400, ActualWidth - 330)) : 0;
        SettingsColumn.Width = new GridLength(show ? Math.Min(parameterWidth, SettingsColumn.MaxWidth) : 0);
        SettingsGap.Width = new GridLength(show ? 8 : 0);
        ParametersToggle.Content = show ? "收起参数" : "显示参数";
    }
    private void SettingsSplitter_DragCompleted(object sender, DragCompletedEventArgs e) => parameterWidth = SettingsColumn.ActualWidth;
    private void PlotLayout_Changed(object sender, SelectionChangedEventArgs e) => UpdatePlotLayout();
    private void Plots_SizeChanged(object sender, SizeChangedEventArgs e) => UpdatePlotLayout();
    private void UpdatePlotLayout()
    {
        if (SignalPlots is null || TimePlot is null || FrequencyPlot is null || SignalPlotPlaceholder is null) return;
        var mode = PlotLayoutSelector.SelectedIndex switch
        {
            1 => 0, 2 => 1, 3 => 2,
            _ => ActualHeight >= 780 && PlotScroll.Visibility != Visibility.Visible ? 0 : observed?.SignalSpectrumPlot is null ? 1 : 2
        };
        var hasRecord = observed?.HasSignalRecording == true;
        SignalPlotPlaceholder.Visibility = !hasRecord || mode == 2 && observed?.SignalSpectrumPlot is null ? Visibility.Visible : Visibility.Collapsed;
        SignalPlotPlaceholderTitle.Text = hasRecord ? "尚未计算频谱" : "先打开信号记录";
        SignalPlotPlaceholderHelp.Text = hasRecord ? "设置分析通道和时间段后，点击“计算当前选段”。也可切换为“仅波形”查看原始记录。"
            : "点击右上方“打开记录…”，或打开带信号记录的工程。";
        if (plotLayout == mode) return;
        plotLayout = mode;
        TimePlot.Visibility = mode == 2 ? Visibility.Collapsed : Visibility.Visible;
        FrequencyPlot.Visibility = mode == 1 ? Visibility.Collapsed : Visibility.Visible;
        PlotDivider.Visibility = mode == 0 ? Visibility.Visible : Visibility.Collapsed;
        TimePlotRow.Height = mode == 2 ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
        FrequencyPlotRow.Height = mode == 1 ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
        TimePlotRow.MinHeight = FrequencyPlotRow.MinHeight = 0;
        PlotDividerRow.Height = new GridLength(mode == 0 ? 8 : 0);
    }
    private void ReadoutsToggle_Click(object sender, RoutedEventArgs e)
    {
        var show = PlotScroll.Visibility != Visibility.Visible;
        PlotScroll.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        ReadoutsToggle.Content = show ? "收起游标与详情" : "游标与详情";
    }
    private void RevealRecord_Click(object sender, RoutedEventArgs e)
    { if (DataContext is MainWindowViewModel m) SignalFileActions.Reveal(this, m.SignalFilePath); }
    private void CopyRecordPath_Click(object sender, RoutedEventArgs e)
    { if (DataContext is MainWindowViewModel m) SignalFileActions.CopyPath(this, m.SignalFilePath); }
    private void Observe(MainWindowViewModel? model)
    {
        if (observed is not null) { observed.PropertyChanged -= ModelChanged; observed.CancelSignalViewport(); }
        viewportTimer.Stop(); EndDrag(); DetachAxis(); observed = model;
        if (observed is not null) { observed.PropertyChanged += ModelChanged; AttachAxis(); }
        UpdateParameters(); UpdatePlotLayout(); UpdateRecordDetails();
    }
    private void ModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainWindowViewModel.IsSignalWorkspaceReadOnly) or nameof(MainWindowViewModel.HasError)
            or nameof(MainWindowViewModel.IsSignalInterrupted) or nameof(MainWindowViewModel.HasPendingSignalRecipe)) UpdateRecordDetails();
        if (e.PropertyName == nameof(MainWindowViewModel.SignalTimePlot)) { EndDrag(); AttachAxis(); }
        else if (e.PropertyName == nameof(MainWindowViewModel.SignalSpectrumPlot)) UpdatePlotLayout();
        else if (e.PropertyName == nameof(MainWindowViewModel.IsBusy))
        {
            if (observed?.IsBusy == true) { viewportTimer.Stop(); EndDrag(); observed.CancelSignalViewport(); }
            else ScheduleViewport();
        }
    }
    // OxyPlot 2.2 exposes this event; its deprecation targets a future 4.0 API.
#pragma warning disable CS0618
    private void DetachAxis()
    {
        if (observedAxis is not null) observedAxis.AxisChanged -= AxisChanged;
        observedAxis = null; observedPlot = null;
    }
    private void AttachAxis()
    {
        DetachAxis(); observedPlot = observed?.SignalTimePlot;
        observedAxis = observedPlot?.Axes.Single(a => a.Position == AxisPosition.Bottom);
        if (observedAxis is not null) observedAxis.AxisChanged += AxisChanged;
        ScheduleViewport();
    }
#pragma warning restore CS0618
    private void AxisChanged(object? sender, AxisChangedEventArgs e) => ScheduleViewport();
    private void ScheduleViewport()
    {
        viewportTimer.Stop();
        if (observed?.CanInspectSignal == true && drag is null) { observed.CancelSignalViewport(); viewportTimer.Start(); }
    }
    private async void TimePlot_Down(object sender, MouseButtonEventArgs e)
    {
        if (observed is { CanReadSignal: true } readingModel && readingModel.SignalCursorMode.Slot != 0 && !Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) && observedPlot is not null && observedAxis is not null)
        {
            var p = e.GetPosition(TimePlot);
            if (observedPlot.PlotArea.Contains(new ScreenPoint(p.X, p.Y)))
            { e.Handled = true; await readingModel.PinSignalTimeAsync(observedAxis.InverseTransform(p.X), readingModel.SignalCursorMode.Slot); }
            return;
        }
        if (observed is not { CanInspectSignal: true } model || observedAxis is null || observedPlot is null ||
            (!model.SelectSignalOnChart && !Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))) return;
        var point = e.GetPosition(TimePlot);
        if (!observedPlot.PlotArea.Contains(new ScreenPoint(point.X, point.Y))) return;
        viewportTimer.Stop(); model.CancelSignalViewport(); dragStart = observedAxis.InverseTransform(point.X); dragScreen = point;
        drag = new RectangleAnnotation { MinimumX = dragStart, MaximumX = dragStart, Fill = OxyColor.FromAColor(45, OxyColor.Parse("#2458A6")), Stroke = OxyColor.Parse("#2458A6"), StrokeThickness = 1 };
        observedPlot.Annotations.Add(drag); TimePlot.CaptureMouse(); e.Handled = true;
    }
    private void TimePlot_Move(object sender, MouseEventArgs e)
    {
        if (drag is null || observedAxis is null || observedPlot is null) return;
        var x = Math.Clamp(e.GetPosition(TimePlot).X, observedPlot.PlotArea.Left, observedPlot.PlotArea.Right);
        var end = observedAxis.InverseTransform(x); drag.MinimumX = Math.Min(dragStart, end); drag.MaximumX = Math.Max(dragStart, end);
        observedPlot.InvalidatePlot(false); e.Handled = true;
    }
    private void TimePlot_Up(object sender, MouseButtonEventArgs e)
    {
        if (drag is null || observedAxis is null || observedPlot is null) return;
        var point = e.GetPosition(TimePlot); var end = observedAxis.InverseTransform(Math.Clamp(point.X, observedPlot.PlotArea.Left, observedPlot.PlotArea.Right));
        var begin = dragStart; var moved = Math.Abs(point.X - dragScreen.X) >= 4;
        EndDrag(); if (moved) observed?.SelectSignalRange(begin, end); else ScheduleViewport(); e.Handled = true;
    }
    private void TimePlot_LostCapture(object sender, MouseEventArgs e) { EndDrag(); ScheduleViewport(); }
    private void TimePlot_KeyDown(object sender, KeyEventArgs e) { if (e.Key == Key.Escape && drag is not null) { EndDrag(); ScheduleViewport(); e.Handled = true; } }
    private void EndDrag()
    {
        if (drag is null) return;
        observedPlot?.Annotations.Remove(drag); drag = null; TimePlot.ReleaseMouseCapture(); observedPlot?.InvalidatePlot(false);
    }
    private async void Open_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel { CanImport: true } model) return;
        var dialog = new OpenFileDialog { Title = "打开信号记录", Filter = "信号记录 (*.mtsignal)|*.mtsignal", CheckFileExists = true };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true) await model.OpenSignalAsync(dialog.FileName);
    }
    private async void Recipe_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel { CanImport: true } model) return;
        var dialog = new OpenFileDialog { Title = "打开信号分析方案", Filter = "信号分析方案 (*.json)|*.json", CheckFileExists = true };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true) await model.OpenSignalRecipeAsync(dialog.FileName);
    }
    private void Cancel_Click(object sender, RoutedEventArgs e) { if (DataContext is MainWindowViewModel model) model.StopSignalOperation(); }
    private void RestoreCalibration_Click(object sender, RoutedEventArgs e) { if (DataContext is MainWindowViewModel model) model.UseRecordedSignalCalibration(); }
    private void FrequencyPlot_Down(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is not MainWindowViewModel { CanReadSignal: true, SignalSpectrumPlot: { } plot } model || model.SignalCursorMode.Slot == 0) return;
        var point = e.GetPosition(FrequencyPlot); if (!plot.PlotArea.Contains(new ScreenPoint(point.X, point.Y))) return;
        e.Handled = true; model.PinSignalFrequency(plot.Axes.Single(a => a.Position == AxisPosition.Bottom).InverseTransform(point.X), model.SignalCursorMode.Slot);
    }
    private async void PinCursor_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel { CanReadSignal: true } model && sender is Button { Tag: string kind })
            await model.PinSignalInputAsync(kind.StartsWith("time", StringComparison.Ordinal), kind.EndsWith("a", StringComparison.Ordinal) ? 1 : 2);
    }
    private void ClearCursors_Click(object sender, RoutedEventArgs e) { if (DataContext is MainWindowViewModel { CanReadSignal: true } model) model.ClearSignalReadings(); }
    private void ShowPeak_Click(object sender, RoutedEventArgs e) { ResultTabs.SelectedIndex = 0; PlotLayoutSelector.SelectedIndex = 3; }
    private async void LocateOverload_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel { CanLocateSignalOverload: true } model) return;
        ResultTabs.SelectedIndex = 0; PlotLayoutSelector.SelectedIndex = 2; await model.LocateSignalOverloadAsync();
    }
    private async void LocateRecord_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel { CanManageSignalRecord: true } model) return;
        var dialog = new OpenFileDialog { Title = "定位同一份原始信号记录", Filter = "信号记录 (*.mtsignal)|*.mtsignal", CheckFileExists = true };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true) await model.RelinkSelectedSignalAsync(dialog.FileName);
    }
    private async void LocateRecipe_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel { CanImport: true, HasPendingSignalRecipe: true } model) return;
        var dialog = new OpenFileDialog { Title = "定位分析方案对应的原始记录", Filter = "信号记录 (*.mtsignal)|*.mtsignal", CheckFileExists = true };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true) await model.RelinkSignalRecipeAsync(dialog.FileName);
    }
    private void RemoveRecord_Click(object sender, RoutedEventArgs e) { if (DataContext is MainWindowViewModel model) model.RemoveSelectedSignalRecord(); }
    private async void Export_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel model || sender is not Button { Tag: string kind } || (kind == "recipe" ? !model.CanSaveSignalRecipe : !model.CanExportSignal)) return;
        var dialog = new SaveFileDialog { Title = "保存信号分析输出", Filter = kind == "recipe" ? "信号分析方案 (*.json)|*.json" : "CSV 数据 (*.csv)|*.csv",
            DefaultExt = kind == "recipe" ? ".json" : ".csv", AddExtension = true, OverwritePrompt = true,
            FileName = Path.GetFileNameWithoutExtension(model.SignalFilePath) + "-" + kind + (kind == "recipe" ? ".json" : ".csv") };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true) await model.SaveSignalOutputAsync(dialog.FileName, kind);
    }
}
