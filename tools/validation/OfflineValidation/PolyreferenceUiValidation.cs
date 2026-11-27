using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ModalTesting.Core.Models;
using ModalTesting.Desktop;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;

internal static partial class Program
{
    private static async Task ValidatePolyreferenceUi()
    {
        var output = Path.GetFullPath("artifacts/validation/polyreference-ui/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")); Directory.CreateDirectory(output);
        var errors = new BindingErrors(); var old = PresentationTraceSources.DataBindingSource.Switch.Level;
        PresentationTraceSources.DataBindingSource.Listeners.Add(errors); PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var hardware = new UnifiedNoHardware(); var vm = new MainWindowViewModel(hardware);
        var window = new MainWindow(vm) { ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -32000, Top = -32000, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize };
        var root = (FrameworkElement)window.Content; var images = new List<string>();
        try
        {
            window.Show(); var input = PolyreferenceFixture.Create(secondHz: 102); var path = Path.Combine(output, "matrix.mtproj");
            await new ProjectStore().SaveFileAsync(path, new ModalProject(input.Measurements, input.Measurements[0].Definition.Id));
            Require(await vm.OpenProjectAsync(path), vm.ErrorMessage); vm.SelectedTab = 7; vm.CommonMethod = vm.CommonMethods[2];
            vm.SharedMinimum = "20"; vm.SharedMaximum = "300"; vm.PolyHighDegree = "8";
            await Render("method-wide", 1200, 820);
            var matrix = Descendants(root).OfType<FrfMatrixPanel>().Single(); Require(((Expander)matrix.FindName("MatrixSection")).IsExpanded, "Matrix confirmation hidden");
            Require(((FrameworkElement)matrix.FindName("MatrixPlot")).Visibility == Visibility.Collapsed, "Empty CMIF plot consumes space");
            vm.MatrixConditionsConfirmed = true; await vm.ScanPolyreferenceAsync(); Require(vm.Polyreference is not null, vm.ErrorMessage);
            var view = Descendants(root).OfType<PolyreferencePanel>().Single();
            await Render("scan-small", 760, 600, (FrameworkElement)view.FindName("ResultState"));
            vm.SuggestPolyCommand.Execute(null); Require(vm.PolyCandidates.Count(r => r.Included) == 2, "Close modes not selected separately");
            await vm.ReconstructPolyreferenceAsync(); Require(vm.PolyModes.Count == 2, vm.ErrorMessage);
            vm.CommonWorkflowStep=1; await Render("stability-wide", 1200, 820, (FrameworkElement)view.FindName("StabilityPlot"));
            await Render("stability-small", 760, 600, (FrameworkElement)view.FindName("StabilityPlot"));
            var plot = (OxyPlot.Wpf.PlotView)view.FindName("StabilityPlot"); var p = vm.PolyModes.Last();
            var x = plot.Model.Axes.First(a => a.Position == OxyPlot.Axes.AxisPosition.Bottom); var y = plot.Model.Axes.First(a => a.Position == OxyPlot.Axes.AxisPosition.Left);
            var hit = typeof(PolyreferencePanel).GetMethod("Hit", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            var key = (string?)hit.Invoke(view, [new Point(x.Transform(p.FrequencyHz), y.Transform(p.Degree))]); Require(key == p.Key, "Pixel hit mismatch");
            vm.SelectPolyreferencePole(key!); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            var candidates = (DataGrid)view.FindName("Candidates"); candidates.ScrollIntoView(vm.PolyCandidate);
            Require(candidates.SelectedItem == vm.PolyCandidate, "Plot selection not linked to table");
            Require(vm.PolyCandidateDetail.Contains("参与 MAC") && vm.PolyCandidateDetail.Contains("参考参与分量"), "Candidate evidence missing");
            await Render("evidence-small", 760, 600, (FrameworkElement)view.FindName("CandidateDetail"));
            await Render("reconstruction-small", 760, 600, (FrameworkElement)view.FindName("CellErrors"));
            await Render("fit-small", 760, 600, (FrameworkElement)view.FindName("FitPlot"));
            vm.PolyCurve = "相位"; await Render("phase-small", 760, 600, (FrameworkElement)view.FindName("FitPlot"));
            var preserved = vm.PolyStabilityPlot; vm.FocusPolyPoleCommand.Execute(null); vm.PolyCandidate = vm.PolyCandidates.First();
            Require(ReferenceEquals(preserved, vm.PolyStabilityPlot), "Selection reset the stability viewport");
            Require(vm.SaveAnalysisVersion(), vm.ErrorMessage); Require(vm.LoadAnalysisVersion(), vm.ErrorMessage); Require(vm.SaveAnalysisVersion(), vm.ErrorMessage);
            vm.VersionModeA = vm.VersionAModes[0]; vm.VersionModeB = vm.VersionBModes[0];
            var versions = new AnalysisVersionsWindow(vm, false); PrepareOffscreen(versions); versions.Show();
            try { await RenderVersionWindow(versions, Path.Combine(output, "versions-wide.png"), 1200, 820); await RenderVersionWindow(versions, Path.Combine(output, "versions-small.png"), 760, 600); }
            finally { versions.Close(); }
            Require(await vm.ExportAnalysisVersionAsync(Path.Combine(output, "comparison.csv"), ModalTesting.Storage.Exports.ExportContent.Comparison, comparison: true), vm.ErrorMessage);
            Require(await vm.SaveProjectAsync(path), vm.ErrorMessage); Require(await vm.OpenProjectAsync(path), vm.ErrorMessage);
            Require(vm.PolyModes.Count == 2 && !vm.PolySettingsChanged && !vm.IsDirty && vm.SelectedTab == 7, "Saved fit not restored");
            Require(vm.AnalysisVersions.Count == 2, "Named versions not restored");
            vm.SharedMaximum = "250"; Require(vm.PolySettingsChanged, "Draft mismatch hidden");
            vm.CommonWorkflowStep=1; await Render("changed-settings-small", 760, 600, (FrameworkElement)view.FindName("ResultState"));
            var repeated = PolyreferenceFixture.ThreeReferences(middleSpacing: 0); var groupPath = Path.Combine(output, "groups.mtproj");
            await new ProjectStore().SaveFileAsync(groupPath, new ModalProject(repeated.Measurements, repeated.Measurements[0].Definition.Id));
            Require(await vm.OpenProjectAsync(groupPath), vm.ErrorMessage); vm.SelectedTab = 7; vm.CommonMethod = vm.CommonMethods[2];
            vm.SharedMinimum = "20"; vm.SharedMaximum = "300"; vm.PolyHighDegree = "12"; vm.MatrixConditionsConfirmed = true;
            await vm.ScanPolyreferenceAsync(); Require(vm.PolyGroups.Any(g => g.Recommended), vm.ErrorMessage + " No stable repeated group");
            vm.SuggestPolyCommand.Execute(null); Require(vm.PolyCandidates.Count(r => r.Included) == 4, "Repeated group was not selected whole");
            await vm.ReconstructPolyreferenceAsync(); Require(vm.PolyModes.Count == 4, vm.ErrorMessage);
            vm.PolyGroup = vm.PolyGroups.Last(g => g.Members.All(k => vm.PolyModes.Any(p => p.Key == k)));
            ((Expander)view.FindName("GroupSection")).IsExpanded = true;
            vm.CommonWorkflowStep=1; await Render("groups-wide", 1200, 820, (FrameworkElement)view.FindName("GroupSection"));
            await Render("groups-small", 760, 600, (FrameworkElement)view.FindName("GroupTable"));
            await Render("group-evidence-small", 760, 600, (FrameworkElement)view.FindName("GroupDetail"));
            var groupCount = vm.PolyGroups.Count; Require(await vm.SaveProjectAsync(groupPath), vm.ErrorMessage); Require(await vm.OpenProjectAsync(groupPath), vm.ErrorMessage);
            Require(vm.PolyGroups.Count == groupCount && vm.PolyModes.Count == 4, "Group evidence did not reopen");
            Require(hardware.Calls == 0, "Hardware used"); Require(errors.Messages.Count == 0, string.Join("\n", errors.Messages));
            await File.WriteAllTextAsync(Path.Combine(output, "report.json"), JsonSerializer.Serialize(new
            {
                HardwareCalls = hardware.Calls, BindingErrors = errors.Messages, Reopened = true, PlotHitMatched = true, VersionsRestored = 2, ViewportPreserved = true, GroupsRestored = groupCount,
                Frequencies = vm.PolyModes.Select(m => m.FrequencyHz), RelativeErrors = vm.Polyreference!.Reconstruction!.RelativeErrors,
                Screenshots = images
            }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("Polyreference UI validation passed: " + output);
        }
        finally { window.DataContext = null; vm.DisposeSignals(); window.Close(); PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); PresentationTraceSources.DataBindingSource.Switch.Level = old; }
        async Task Render(string name, int width, int height, FrameworkElement? target = null)
        {
            window.Width = width; window.Height = height; root.Measure(new Size(width, height)); root.Arrange(new Rect(0, 0, width, height)); root.UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); root.UpdateLayout(); target?.BringIntoView();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); root.UpdateLayout();
            var image = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32); image.Render(root);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(image));
            var file = Path.Combine(output, name + ".png"); using var stream = File.Create(file); encoder.Save(stream); images.Add(file);
        }
    }
}
