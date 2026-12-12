using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Core.Models;

namespace ModalTesting.Desktop.Views;

public partial class ModalAnalysisView : UserControl
{
    private void LocalBounds_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm || vm.CreateLocalBoundsEditor(false) is not { } editor) return;
        var window = new LocalModalBoundsWindow(editor) { Owner = Window.GetWindow(this) };
        if (window.ShowDialog() == true) vm.ApplyLocalBounds(editor, false);
    }
    private void ResetLocalBounds_Click(object sender, RoutedEventArgs e)
    { if (DataContext is MainWindowViewModel vm) vm.ResetLocalBounds(false); }
    private void TransferSource_Click(object sender, RoutedEventArgs e)
    { if (DataContext is MainWindowViewModel model) model.OpenSavedFrequencyWorkspace(); }
    private MainWindowViewModel? observedModel;
    private ModalComparisonWindow? comparison;
    private object? scrollContext;

    public ModalAnalysisView()
    {
        InitializeComponent();
        ResultTableFocus.Enable(CurrentParametersTable);
        ResultTableSort.Enable(CurrentParametersTable);
        ResultTableCopy.Enable(CurrentParametersTable, text => ParameterCopyStatus.Text = text);
        ResultTableFocus.Enable(ModesTable);
        ResultTableSort.Enable(ModesTable);
        ResultTableCopy.Enable(ModesTable, text => LocalParameterCopyStatus.Text = text);
        DataContextChanged += (_, _) => Observe(DataContext as MainWindowViewModel);
        Loaded += (_, _) =>
        {
            Observe(DataContext as MainWindowViewModel);
            FollowCurrentMode();
            FollowAnalysisContext();
            FollowRealModalRequest();
            FollowResultsRequest();
        };
        Unloaded += (_, _) => Observe(null);
        IsVisibleChanged += (_, _) => { if (IsVisible) { FollowRealModalRequest(); FollowResultsRequest(); } };
    }

    private void Observe(MainWindowViewModel? model)
    {
        if (observedModel == model) return;
        if (observedModel is not null) observedModel.PropertyChanged -= ModelChanged;
        observedModel = model;
        if (observedModel is not null) observedModel.PropertyChanged += ModelChanged;
        if (IsLoaded) FollowAnalysisContext();
    }

    private void ModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainWindowViewModel.CurrentEquivalentParameters)) ParameterCopyStatus.Text = "";
        if (e.PropertyName is nameof(MainWindowViewModel.SelectedEquivalentParameter) or nameof(MainWindowViewModel.SelectedLocalAnalysisMode)) FollowCurrentMode();
        if(e.PropertyName==nameof(MainWindowViewModel.SingleModalResultsRequested)) FollowResultsRequest();
        if (e.PropertyName == nameof(MainWindowViewModel.RealModalNavigationRequested)) FollowRealModalRequest();
        if (e.PropertyName is nameof(MainWindowViewModel.AnalysisSource) or nameof(MainWindowViewModel.AnalysisMethod)
            or nameof(MainWindowViewModel.SelectedMeasurement))
            FollowAnalysisContext();
    }
    private void FollowAnalysisContext()
    {
        if (observedModel is not { } vm) return;
        var context = (vm, vm.CurrentMeasurement?.Id, vm.AnalysisSource.Kind, vm.AnalysisMethod.Kind);
        if (Equals(scrollContext, context)) return;
        scrollContext = context;
        // Returning from export is the same page; a different measurement, source or method starts at the top.
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(ResultsScroll.ScrollToTop));
    }
    private void ParameterCellChanged(object? sender, EventArgs e)
    {
        if (DataContext is MainWindowViewModel vm && CurrentParametersTable.CurrentCell.Item is SingleFrfParameter mode) vm.SelectedEquivalentParameter = mode;
    }
    private void LocalParameterCellChanged(object? sender, EventArgs e)
    {
        if (DataContext is MainWindowViewModel vm && ModesTable.CurrentCell.Item is AnalysisModeRow mode) vm.SelectedLocalAnalysisMode = mode;
    }
    private void FollowCurrentMode()
    {
        ResultTableFocus.Follow(CurrentParametersTable, observedModel?.SelectedEquivalentParameter);
        ResultTableFocus.Follow(ModesTable, observedModel?.SelectedLocalAnalysisMode);
    }
    private void OpenComparisonWindow(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel { HasAnyReconstruction: true } vm) return;
        if (comparison is not null) { comparison.ShowForReview(); return; }
        comparison = new(new SingleComparisonModel(vm)) { Owner = Window.GetWindow(this) };
        comparison.Closed += (_, _) => comparison = null;
        comparison.Show();
    }
    private void FollowRealModalRequest()
    {
        if (IsLoaded && IsVisible && observedModel?.ConsumeRealModalNavigationRequest() == true)
        {
            RealDynamicsPanel.IsSelected = true;
            ScrollToSection(RefinementWorkspace);
        }
    }

    private void FollowResultsRequest()
    {
        if(IsLoaded && IsVisible && observedModel?.ConsumeSingleModalResultsRequest()==true) ScrollToSection(CurrentParametersPanel);
    }

    private Point? poleDown;
    private void PoleDown(object sender, System.Windows.Input.MouseButtonEventArgs e) => poleDown=e.GetPosition(StabilityPlot);
    private void PoleUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        var position=e.GetPosition(StabilityPlot);
        if (TogglePoleAt(poleDown, position)) e.Handled=true;
        poleDown=null;
    }
    internal bool TogglePoleAt(Point? down, Point position)
    {
        if (!PolePlotInteraction.Click(down, position) || DataContext is not MainWindowViewModel { IsBusy: false } vm ||
            PolePlotInteraction.Hit(StabilityPlot, position, vm.AdvancedRows) is not { } key) return false;
        vm.ToggleSinglePole(key); return true;
    }
    private void ToggleSettings(object sender, RoutedEventArgs e)
    {
        var hide=SettingsCard.Visibility==Visibility.Visible;
        SettingsCard.Visibility=hide ? Visibility.Collapsed : Visibility.Visible;
        SettingsColumn.Width=new GridLength(hide ? 0 : 244);SettingsGap.Width=new GridLength(hide ? 0 : 16);
        ToggleAnalysisSettings.Content=hide ? "展开设置" : "收起设置";
    }
    private void ScrollToSection(FrameworkElement section)
    {
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(()=>
        {
            ResultsScroll.UpdateLayout();var y=section.TransformToAncestor(ResultsScroll).Transform(new Point()).Y;
            ResultsScroll.ScrollToVerticalOffset(ResultsScroll.VerticalOffset+y);
        }));
    }
    private void ShowSingleCandidates(object sender, RoutedEventArgs e) { CandidateListPanel.IsExpanded = true; ScrollToSection(AdvancedPoles); }
    private void ShowRealModal(object sender, RoutedEventArgs e) { RealDynamicsPanel.IsSelected = true; ScrollToSection(RefinementWorkspace); }
    private void ShowStability(object sender, RoutedEventArgs e) => ScrollToSection(StabilityPlot);
    private void ShowComputedCurves(object sender, RoutedEventArgs e) => ScrollToSection(CurrentParametersPanel);
    private void ExportCurrentParameters_Click(object sender, RoutedEventArgs e)
    {
        if (observedModel is { } model) model.PrepareCurrentDynamicsExport();
    }
    private void ShowPolicyComparison(object sender, RoutedEventArgs e)
    {
        if (observedModel is { CanCompareSinglePolicies: true, AdvancedModal: { } scan, AdvancedCandidate: { } candidate })
            new SinglePolicyAuditWindow(new(scan, candidate.Pole.Key)) { Owner = Window.GetWindow(this) }.ShowDialog();
    }
    private async void FollowCandidateAdvice(object sender, RoutedEventArgs e)
    {
        if (observedModel is not { CanFollowSingleCandidate: true, SingleCandidateNextStep: { } advice } model) return;
        if (advice.TargetKey is { } key && model.AdvancedRows.FirstOrDefault(r => r.Pole.Key == key) is { } target)
            model.AdvancedCandidate = target;
        switch (advice.Step)
        {
            case CandidateNextStep.Review: await model.ReviewSingleCandidatesAsync(); break;
            case CandidateNextStep.Chain: ShowSingleChain(sender, e); break;
            case CandidateNextStep.Coverage:
            case CandidateNextStep.Resolution:
            case CandidateNextStep.Noise:
                new ModalInputDiagnosisWindow(model, advice.Step) { Owner = Window.GetWindow(this) }.ShowDialog(); break;
            default: ShowSingleCandidateEvidence(sender, e); break;
        }
    }
    private void ShowModalInput(object sender, RoutedEventArgs e)
    {
        if (observedModel is { CanReviewModalInput: true } model)
            new ModalInputDiagnosisWindow(model) { Owner = Window.GetWindow(this) }.ShowDialog();
    }
    private void ShowSingleChain(object sender, RoutedEventArgs e)
    {
        if (observedModel is { IsBusy: false, HasAdvancedScan: true } model)
            new SingleCandidateInspectorWindow(model) { Owner = Window.GetWindow(this) }.ShowDialog();
    }
    private void ShowDuplicateReview(object sender, RoutedEventArgs e)
    {
        if(observedModel is {CanReviewSingleDuplicates:true} model)
            new SingleDuplicateReviewWindow(model){Owner=Window.GetWindow(this)}.ShowDialog();
    }
    private void ShowSingleVersions(object sender, RoutedEventArgs e)
    {
        SingleVersionsPanel.OpenVersions();
    }
    private void ShowSingleCandidateEvidence(object sender, RoutedEventArgs e)
    {
        SingleCandidateEvidencePanel.IsExpanded = true; SingleCandidateEvidencePanel.UpdateLayout();
        ScrollToSection(CandidateDecisionCard);
    }
    private void ShowSingleRefinement(object sender, RoutedEventArgs e)
    {
        SingleRefinementPanel.IsSelected = true; SingleRefinementPanel.UpdateLayout();
        ScrollToSection(RefinementWorkspace);
    }
    private void Fit_Click(object sender, RoutedEventArgs e) => ResultsScroll.ScrollToTop();

    private void Preview_Click(object sender, RoutedEventArgs e)
    {
        // Routed commands update the preview after Click; wait until its expanded layout is ready.
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            if (observedModel is { HasAnalysisInput: true, HasError: false })
                InputPreview.BringIntoView(new Rect(0, 0, InputPreview.ActualWidth, 28));
        }));
    }
}
