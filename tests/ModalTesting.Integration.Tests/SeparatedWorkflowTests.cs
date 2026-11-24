using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ModalTesting.Desktop;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.TestSupport;

namespace ModalTesting.Integration.Tests;
public sealed partial class SignalWorkflowTests
{
    [Fact]
    public Task OrdinarySignalsFinishWithoutForcePairOrModalNavigationAndReopenInSignalWorkflow() => OnDispatcher(async () =>
    {
        using var files = new Files(); var model = new MainWindowViewModel(new NoHardware());
        var window = new MainWindow(model); var root = (FrameworkElement)window.Content;
        try
        {
            Layout(root); await Dispatcher.Yield(DispatcherPriority.DataBind);
            Assert.False(model.IsModalWorkflow);
            Assert.Equal(Visibility.Collapsed, ((FrameworkElement)window.FindName("FrequencyPairSetup")).Visibility);
            Assert.Equal(new[] { 0, 9, 10 }, ((ListBox)window.FindName("PageNavigation")).Items.OfType<ListBoxItem>().Where(i => i.Visibility == Visibility.Visible).Select(i => (int)i.Tag));
            var id = model.CurrentMeasurement!.Id;
            Assert.True(await model.OpenSignalAsync(await files.Record())); await model.AnalyzeSignalAsync();
            Assert.NotNull(model.SignalResult); Assert.True(model.CanExportSignal); Assert.False(model.IsModalWorkflow);
            Assert.Equal(id, model.CurrentMeasurement.Id); Assert.Equal("", model.CurrentMeasurement.Excitation.Code);
            Assert.True(await model.SaveProjectAsync(files.Path("signals.mtproj")), model.ErrorMessage);
            model.WorkflowIndex = 1; model.NewProject(); Assert.False(model.IsModalWorkflow);
            Assert.True(await model.OpenProjectAsync(files.Path("signals.mtproj")), model.ErrorMessage);
            Assert.False(model.IsModalWorkflow); Assert.NotNull(model.SignalResult); Assert.Single(model.ProjectSignalRecords);
        }
        finally { window.DataContext = null; model.NewProject(); model.DisposeSignals(); window.Close(); }
    });

    [Fact]
    public Task FrequencyDraftSurvivesNavigationAndRequiresConfirmationBeforeReplacement() => OnDispatcher(async () =>
    {
        using var files = new Files(); var model = new MainWindowViewModel(new NoHardware());
        try
        {
            await model.OpenSignalAsync(await TransferRecord(files)); TransferOptions(model);
            Assert.True(model.PrepareFrequencyWorkspace()); var editor = model.FrequencyTransferEditor!;
            Assert.True(model.IsModalWorkflow); Assert.Equal(4, model.SelectedTab);
            var calculation = model.ComputeSignalTransferAsync(editor); Assert.True(model.IsBusy);
            model.WorkflowIndex = 0; Assert.True(model.IsModalWorkflow); Assert.False(model.PrepareFrequencyWorkspace());
            await calculation; Assert.True(editor.HasResults, editor.Message);
            model.SelectedTab = 10; model.SignalEndSeconds = "2";
            model.WorkflowIndex = 0; model.SelectedTab = 4;
            Assert.Same(editor, model.FrequencyTransferEditor); Assert.Equal(3072, editor.Options.SampleCount);
            Assert.False(model.PrepareFrequencyWorkspace(_ => false)); Assert.Same(editor, model.FrequencyTransferEditor);
            Assert.True(model.PrepareFrequencyWorkspace(_ => true)); Assert.NotSame(editor, model.FrequencyTransferEditor);
            Assert.Equal(2048, model.FrequencyTransferEditor!.Options.SampleCount); Assert.False(model.FrequencyTransferEditor.HasResults);
            await model.OpenSignalAsync(await files.Record());
            Assert.Null(model.FrequencyTransferEditor); Assert.True(model.ShowFrequencyEmpty);
        }
        finally { model.DisposeSignals(); }
    });

    [Fact]
    public Task SavingFrequencyDoesNotRequireModalFitAndSavedSourceRemainsIndependentOfNewRecord() => OnDispatcher(async () =>
    {
        using var files = new Files(); var model = new MainWindowViewModel(new NoHardware());
        try
        {
            await model.OpenSignalAsync(await TransferRecord(files)); TransferOptions(model); Assert.True(model.PrepareFrequencyWorkspace());
            var editor = model.FrequencyTransferEditor!; await model.ComputeSignalTransferAsync(editor);
            editor.MinimumHz = "90"; editor.MaximumHz = "150";
            Assert.True(model.AddSignalTransferMeasurements(editor, false), editor.Message);
            Assert.Equal(4, model.SelectedTab); Assert.False(model.HasFit); Assert.False(model.HasMultiMode);
            Assert.Equal(FrequencySourceKind.SavedH1, model.SelectedFrequencySource!.Kind);
            var saved = model.FrequencyTransferEditor!; Assert.True(saved.IsSaved); Assert.True(saved.HasResults);
            Assert.False(saved.CanCompute); Assert.False(saved.CanAdd); Assert.True(model.CanEnterModalFromFrequency);
            var path = files.Path("frequency-only.mtproj"); Assert.True(await model.SaveProjectAsync(path), model.ErrorMessage);
            await model.OpenSignalAsync(await files.Record()); model.OpenSavedFrequencyWorkspace();
            Assert.Same(saved, model.FrequencyTransferEditor); Assert.Equal(editor.Header.Id, saved.Header.Id);
            Assert.True(await model.OpenProjectAsync(path), model.ErrorMessage); model.OpenSavedFrequencyWorkspace();
            Assert.True(model.IsModalWorkflow); Assert.Equal(editor.Header.Id, model.FrequencyTransferEditor!.Header.Id);
            model.EnterModalFromFrequency(); Assert.Equal(2, model.SelectedTab); Assert.False(model.HasFit);
        }
        finally { model.DisposeSignals(); }
    });

    [Fact]
    public Task UnifiedFrequencyPageSelectsImportedAndLegacyInputsWithoutMixingThem() => OnDispatcher(async () =>
    {
        using var files = new Files(); var model = new MainWindowViewModel(new NoHardware());
        try
        {
            await model.CaptureFixtureAsync(false); model.AcceptImpactCommand.Execute(null); await model.ComputeSpectraAsync();
            model.SelectedTab = 4; Assert.True(model.ShowLegacyFrequency); Assert.True(model.CanEnterModalFromFrequency);
            var legacy = model.Spectra;
            await model.ImportAsync(await MultiPointFixture.WriteAsync(Path.GetDirectoryName(files.Path("dummy"))!, 0), _ => null);
            model.SelectedTab = 4;
            model.SelectedFrequencySource = model.FrequencySources.Single(s => s.Kind == FrequencySourceKind.ImportedFrf);
            Assert.True(model.ShowImportedFrequency); Assert.Null(model.FrequencyTransferEditor); Assert.Contains("无相干数据", model.FrequencyContext);
            model.SelectedFrequencySource = model.FrequencySources.Single(s => s.Kind == FrequencySourceKind.LegacyImpacts);
            Assert.True(model.ShowLegacyFrequency); Assert.Same(legacy, model.Spectra);
            model.EnterModalFromFrequency(); Assert.Equal(2, model.SelectedTab);
            model.NewProject(); Assert.False(model.IsModalWorkflow); Assert.True(model.ShowFrequencyEmpty);
        }
        finally { model.DisposeSignals(); }
    });
}
