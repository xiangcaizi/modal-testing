using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Threading;
using ModalTesting.Desktop;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;

internal static partial class Program
{
    private static async Task ValidateModalDefaultsFeedback()
    {
        var output = Path.GetFullPath("artifacts/validation/modal-defaults-feedback/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")); Directory.CreateDirectory(output);
        var errors = new BindingErrors(); var previous = PresentationTraceSources.DataBindingSource.Switch.Level;
        PresentationTraceSources.DataBindingSource.Listeners.Add(errors); PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var images = new List<string>(); var hardware = new UnifiedNoHardware();
        try
        {
            foreach (var (path, real) in new[] { (0, false), (0, true), (1, false), (1, true), (2, true) })
            {
                var vm = new MainWindowViewModel(hardware); var window = new MainWindow(vm); PrepareOffscreen(window);
                try
                {
                    var prefix = $"defaults-{path}-{(real ? "real" : "complex")}";
                    var input = Path.Combine(output, prefix + ".mtproj");
                    await new ProjectStore().SaveFileAsync(input, ModalPlotFixture.Create(path));
                    Require(await vm.OpenProjectAsync(input), vm.ErrorMessage);
                    vm.SelectedTab = path == 0 ? 2 : 7; vm.CommonWorkflowStep = 2; window.Show(); await Idle();
                    FrameworkElement panel;
                    if (path == 0)
                    {
                        var single = Descendants(window).OfType<ModalAnalysisView>().Single();
                        ((TabItem)single.FindName(real ? "RealDynamicsPanel" : "SingleRefinementPanel")).IsSelected = true; await Idle();
                        panel = real ? Descendants(single).OfType<RealModalPanel>().Single() : Descendants(single).OfType<ComplexModalSettingsPanel>().Single();
                    }
                    else if (path == 2) { vm.MatrixDynamicsExpanded = true; await Idle(); panel = Descendants(window).OfType<MatrixDynamicsPanel>().Single(); }
                    else
                    {
                        var shared = Descendants(window).OfType<AdvancedSharedPanel>().Single();
                        var section = (Expander)shared.FindName(real ? "RealRefinementPanel" : "RefinementPanel"); section.IsExpanded = true; panel = section;
                    }
                    await Idle();
                    var batch = Descendants(panel).OfType<Expander>().Single(e => Equals(e.Header, "批量设置范围")); batch.IsExpanded = true; await Idle();
                    var high = Descendants(batch).OfType<TextBox>().Single(b => BindingOperations.GetBinding(b, TextBox.TextProperty)?.Path.Path ==
                        (path == 0 ? real ? "RealMaximumDampingPercent" : "ComplexMaximumDampingPercent" : "MaximumDampingPercent"));
                    var apply = Descendants(batch).OfType<Button>().Single(b => Equals(b.Content, "应用到各阶"));
                    Edit("100"); apply.Command.Execute(null); await Idle(); Require(!vm.HasError, "Local validation leaked into global error banner");
                    var text = Descendants(path == 0 && !real ? window : panel).OfType<TextBlock>().Single(t => BindingOperations.GetBinding(t, TextBlock.TextProperty)?.Path.Path ==
                        (path == 0 ? real ? "RealModalRunBlocker" : "ComplexRunBlocker" : "Error"));
                    Require(text.Text.Length > 0, "Local validation message missing");
                    foreach (var width in new[] { 1200, 760 })
                    {
                        window.Width = width; window.Height = width == 760 ? 600 : 820; await Idle(); text.BringIntoView(); await Idle();
                        var box = text.TransformToAncestor(window).TransformBounds(new Rect(text.RenderSize));
                        Require(box.Top >= 0 && box.Bottom <= window.ActualHeight && box.Left >= 0 && box.Right <= window.ActualWidth, "Local feedback cannot be reached in compact layout");
                        var image = Path.Combine(output, prefix + $"-{width}-invalid.png"); await RenderVersionWindow(window, image, width, (int)window.Height); images.Add(image);
                    }
                    Edit("19.9"); await Idle(); Require(text.Text.Length == 0 && !vm.HasError, "Correction retained old error");
                    var fixedImage = Path.Combine(output, prefix + "-760-corrected.png"); await RenderVersionWindow(window, fixedImage, 760, 600); images.Add(fixedImage);
                    void Edit(string value) { high.SetCurrentValue(TextBox.TextProperty, value); high.GetBindingExpression(TextBox.TextProperty)!.UpdateSource(); }
                    async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout(); }
                }
                finally { window.DataContext = null; vm.DisposeSignals(); window.Close(); }
            }
            Require(errors.Messages.Count == 0 && hardware.Calls == 0, string.Join("\n", errors.Messages));
            await File.WriteAllTextAsync(Path.Combine(output, "report.json"), JsonSerializer.Serialize(new { Status = "passed", HardwareCalls = hardware.Calls,
                BindingErrors = errors.Messages, Screenshots = images, Sizes = new[] { new[] { 1200, 820 }, new[] { 760, 600 } } }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("Modal defaults feedback passed: " + output);
        }
        finally { PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); PresentationTraceSources.DataBindingSource.Switch.Level = previous; }
    }
}
