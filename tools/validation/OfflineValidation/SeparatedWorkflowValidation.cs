using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Signals;
using ModalTesting.Desktop;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Signals;
using ModalTesting.Storage.Exports;
using ModalTesting.Desktop.Reporting;
using ModalTesting.TestSupport;

internal static partial class Program
{
    private static async Task ValidateSeparatedWorkflows()
    {
        var output = Path.GetFullPath("artifacts/validation/separated-workflows/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")); Directory.CreateDirectory(output);
        var errors = new BindingErrors(); var level = PresentationTraceSources.DataBindingSource.Switch.Level;
        PresentationTraceSources.DataBindingSource.Listeners.Add(errors); PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var hardware = new UnifiedNoHardware(); var model = new MainWindowViewModel(hardware);
        var window = new MainWindow(model) { ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -32000, Top = -32000, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize };
        var root = (FrameworkElement)window.Content; var images = new List<string>();
        try
        {
            // Run Loaded/visibility transitions in an isolated offscreen window without activating user windows.
            window.Show();
            await Render("ordinary-home-wide", 1200, 820); await Render("ordinary-home-compact", 760, 600);
            Require(!model.IsModalWorkflow && ((FrameworkElement)window.FindName("FrequencyPairSetup")).Visibility == Visibility.Collapsed, "Ordinary workflow requires an excitation pair.");
            var fixture = new SignalTransferFixture.Reader();
            var plain = new SignalHeader(Guid.NewGuid(), fixture.Header.StartedUtc, fixture.Header.Origin, fixture.Header.Device, fixture.Header.SerialNumber,
                fixture.Header.RequestedRateHz, fixture.Header.ActualRateHz, fixture.Header.Channels.Take(2).ToArray());
            var ordinaryPath = await WriteRecord("普通信号.mtsignal", plain);
            Require(await model.OpenSignalAsync(ordinaryPath), model.ErrorMessage);
            model.SignalSegmentLength = "1024"; await model.AnalyzeSignalAsync();
            Require(model.SignalResult is not null && !model.IsModalWorkflow, model.ErrorMessage);
            await Render("ordinary-analysis", 1200, 820);
            Require(await model.SaveProjectAsync(Path.Combine(output, "普通测量.mtproj")), model.ErrorMessage);
            var signal = await WriteRecord("力与响应.mtsignal", fixture.Header);
            var hash = SHA256.HashData(await File.ReadAllBytesAsync(signal));
            Require(await model.OpenSignalAsync(signal), model.ErrorMessage);
            model.SignalStartSeconds = "0"; model.SignalEndSeconds = "3"; model.SignalSegmentLength = "1024"; model.SignalOverlap = 0;
            model.SignalWindow = model.SignalWindows.Single(w => w.Kind == SignalWindow.Rectangular);
            Require(model.PrepareFrequencyWorkspace(), model.ErrorMessage);
            await Render("frequency-setup-wide", 1200, 820); await Render("frequency-setup-compact", 760, 600);
            var frequency = Descendants(root).OfType<FrequencyWorkspaceView>().Single();
            var view = (SignalTransferView)frequency.FindName("TransferWorkspace");
            var editor = model.FrequencyTransferEditor!;
            await model.ComputeSignalTransferAsync(editor); Require(editor.HasResults, editor.Message);
            ((TabControl)view.FindName("TransferTabs")).SelectedIndex = 2;
            await Render("frequency-result-wide", 1200, 820); await Render("frequency-result-compact", 760, 600);
            editor.MinimumHz = "90"; editor.MaximumHz = "150"; editor.ChartTabIndex = 1;
            var draftPath = Path.Combine(output, "未完成频响.mtproj");
            Require(await model.SaveProjectAsync(draftPath), model.ErrorMessage);
            Require(editor.PersistenceSummary.Contains("草稿已随工程保存"), "Draft disk state is unclear.");
            Require(await model.OpenSignalAsync(ordinaryPath), model.ErrorMessage);
            Require(await model.OpenSignalAsync(signal), model.ErrorMessage);
            Require(model.OpenFrequencyForCurrentRecord() && ReferenceEquals(editor, model.FrequencyTransferEditor), "Switching records lost the draft.");
            Require(await model.OpenProjectAsync(draftPath), model.ErrorMessage);
            editor = model.FrequencyTransferEditor!;
            Require(!model.IsDirty && model.SelectedTab == 4 && !editor.IsSaved && editor.HasResults && editor.CanAdd && editor.ChartTabIndex == 1, "Editable draft and work position did not reopen.");
            await Render("reopened-editable-draft-wide", 1200, 820);
            await Render("reopened-editable-draft-compact", 760, 600);
            Require(((FrameworkElement)window.FindName("MeasurementToolbar")).Visibility == Visibility.Collapsed && model.SignalContextTitle.Contains(".mtsignal"), "Draft toolbar shows an unrelated frequency item.");
            Require(((TabControl)view.FindName("ChartTabs")).SelectedIndex == 1 && ((TabControl)view.FindName("TransferTabs")).SelectedIndex == 2, "Visible restored tabs differ from the draft.");
            ((ScrollViewer)frequency.FindName("FrequencyScroll")).ScrollToBottom();
            await Render("frequency-result-compact-scrolled", 760, 600);
            var plot = (FrameworkElement)view.FindName(editor.ChartTabIndex == 1 ? "CoherencePlot" : "TransferPlot");
            Require(plot.ActualHeight >= 180, "Frequency plot collapsed in the minimum window.");
            ((ScrollViewer)frequency.FindName("FrequencyScroll")).ScrollToTop();
            model.SelectedTab = 10; model.SelectedTab = 4; Require(ReferenceEquals(editor, model.FrequencyTransferEditor), "Navigation discarded the draft.");
            ((TabControl)view.FindName("TransferTabs")).SelectedIndex = 3; editor.MinimumHz = "90"; editor.MaximumHz = "150";
            await Render("frequency-save", 1200, 820);
            Require(model.CanEnterModalFromFrequency, "A computed valid draft cannot continue.");
            ((Button)frequency.FindName("EnterModalAnalysis")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Require(model.SelectedTab == 2 && model.Measurements.Count == 2 && !model.HasFit, "Continue did not add the correct H1 or unexpectedly fitted it.");
            await Render("direct-continue-modal", 1200, 820);
            Require(await model.OpenProjectAsync(draftPath), model.ErrorMessage); editor = model.FrequencyTransferEditor!;
            ((TabControl)view.FindName("TransferTabs")).SelectedIndex = 3;
            ((Button)view.FindName("AddTransfer")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Require(model.SelectedTab == 4 && model.CurrentSignalTransfer is not null && !model.HasFit, "Saving frequency forced modal fitting.");
            await Render("saved-frequency", 1200, 820);
            Require(model.FrequencyTransferEditor!.IsSaved, "Saved source is editable.");
            var project = Path.Combine(output, "频响工程.mtproj"); Require(await model.SaveProjectAsync(project), model.ErrorMessage);
            Require(await model.OpenSignalAsync(ordinaryPath), model.ErrorMessage); model.OpenSavedFrequencyWorkspace();
            Require(model.FrequencyTransferEditor!.Header.Id == fixture.Header.Id, "Saved source followed the current raw record.");
            model.EnterModalFromFrequency(); Require(model.SelectedTab == 2, "Cannot continue to modal analysis.");
            await Render("modal-next-step", 1200, 820);
            var modal = Descendants(root).OfType<ModalAnalysisView>().Single();
            var modalSource = (ComboBox)modal.FindName("SourceSelector");
            Require(modalSource.Items.Count == 1 && Descendants(modalSource).OfType<TextBlock>().Any(t => t.Text == "当前频响项"), "Modal input still offers an empty old H1 branch or has a blank label.");
            model.SelectedTab = 7; await Render("shared-sources-wide", 1200, 820); await Render("shared-sources-compact", 760, 600);
            Require(model.SharedSelections.Count == 2 && model.SharedSources.Count == 1, "Empty placeholder leaks into shared fitting.");
            model.SelectedTab = 0; await Render("modal-overview", 1200, 820);
            model.SelectedExportSource = model.ExportSources.Single(s => s.Kind == ExportSource.SignalH1); model.SelectedTab = 6;
            await Render("original-h1-export", 1200, 820); await Render("original-h1-export-compact", 760, 600);
            var exportView = Descendants(root).OfType<ExportView>().Single(); var units = (ComboBox)exportView.FindName("Units");
            Require(Descendants(units).OfType<TextBlock>().Any(t => t.Text == "m/s²/N"), $"Original H1 unit label is blank or incorrect: VM={model.SelectedExportUnitSymbol}, selected={units.SelectedValue}, item={units.SelectedItem}, box={units.SelectionBoxItem}, labels={string.Join('|', Descendants(units).OfType<TextBlock>().Select(t => t.Text))}.");
            model.SelectedExportSource = model.ExportSources.Single(s => s.Kind == ExportSource.ImportedFrf);
            await Render("derived-frf-export-compact", 760, 600);
            Require(Descendants(units).OfType<TextBlock>().Any(t => t.Text == "m/N"), "Derived FRF unit label is blank or incorrect.");
            var report = await ReportRenderer.BuildAsync(AnalysisReport.Prepare(model.CaptureProject(), ExportSource.SignalH1, "离线解析样例", "验证", "0.39.0"));
            foreach (var figure in report.Figures) await File.WriteAllBytesAsync(Path.Combine(output, "report-" + figure.Name), figure.Png);
            Require(await model.OpenProjectAsync(project), model.ErrorMessage); model.OpenSavedFrequencyWorkspace();
            await Render("reopened-frequency-compact", 900, 680);
            model.NewProject(); await model.CaptureFixtureAsync(false); model.AcceptImpactCommand.Execute(null); await model.ComputeSpectraAsync();
            model.SelectedTab = 4; Require(model.ShowLegacyFrequency, "Legacy source not available in unified workspace.");
            await Render("legacy-frequency", 1200, 820);
            Require(((ComboBox)frequency.FindName("FrequencySourceSelector")).SelectedItem is FrequencySourceChoice { Kind: FrequencySourceKind.LegacyImpacts }, "Legacy source selector is blank or stale.");
            var sourceSelector = (ComboBox)frequency.FindName("FrequencySourceSelector");
            Require(Descendants(sourceSelector).OfType<TextBlock>().Any(t => t.Text == model.SelectedFrequencySource!.Label), "Legacy source selection is correct but its visible label is blank.");
            var imported = await MultiPointFixture.WriteAsync(output, 0); await model.ImportAsync(imported, _ => null);
            model.SelectedFrequencySource = model.FrequencySources.Single(s => s.Kind == FrequencySourceKind.ImportedFrf); model.SelectedTab = 4;
            await Render("imported-frequency", 1200, 820);
            var finalHash = SHA256.HashData(await File.ReadAllBytesAsync(signal));
            Require(hash.SequenceEqual(finalHash), "Original recording changed.");
            Require(errors.Messages.Count == 0, string.Join(Environment.NewLine, errors.Messages)); Require(hardware.Calls == 0, "Hardware access during offline verification.");
            await File.WriteAllTextAsync(Path.Combine(output, "validation.json"), JsonSerializer.Serialize(new { Passed = true, Version = typeof(MainWindow).Assembly.GetName().Version?.ToString(3),
                OrdinaryWorkflowIndependent = true, DraftRetained = true, EditableDraftReopened = true, WorkPositionRestored = true, FrequencySavedWithoutModalFit = true, SavedSourceIsolated = true, LegacyAndImportedSources = true,
                DirectContinueWithoutFitting = true, DraftContextIsolated = true, CurrentModalSourceVisible = true, SharedCandidatesFiltered = true, OriginalH1ReportRendered = true,
                RawUnchanged = true, HardwareCalls = hardware.Calls, BindingErrors = errors.Messages, Screenshots = images }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("Separated workflows verified: " + output);
            async Task<string> WriteRecord(string name, SignalHeader header)
            {
                var path = Path.Combine(output, name); await using var writer = await SignalFileWriter.CreateAsync(path, header);
                await writer.AppendAsync(new RawVoltageBlock(0, header.Channels.Count, Enumerable.Range(0, (int)fixture.SampleCount).SelectMany(i => fixture.Values.Take(header.Channels.Count).Select(c => c[i]))));
                await writer.CompleteAsync(fixture.Footer); return path;
            }
        }
        finally
        {
            window.DataContext = null; model.NewProject(); model.DisposeSignals(); window.Close();
            PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); PresentationTraceSources.DataBindingSource.Switch.Level = level;
        }
        async Task Render(string name, int width, int height)
        {
            window.Width = width; window.Height = height;
            root.Measure(new Size(width, height)); root.Arrange(new Rect(0, 0, width, height)); root.UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); root.UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); root.UpdateLayout();
            var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32); bitmap.Render(root);
            var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bitmap));
            var file = Path.Combine(output, name + ".png"); using var stream = File.Create(file); png.Save(stream); images.Add(file);
        }
    }
}
