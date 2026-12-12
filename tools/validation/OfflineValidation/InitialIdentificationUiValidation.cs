using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Threading;
using ModalTesting.Core.Models;
using ModalTesting.Desktop;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;

internal static partial class Program
{
    private static async Task ValidateInitialIdentification()
    {
        static async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); }
        var output=Path.GetFullPath("artifacts/validation/initial-identification-0795");Directory.CreateDirectory(output);
        var errors=new BindingErrors();var old=PresentationTraceSources.DataBindingSource.Switch.Level;
        PresentationTraceSources.DataBindingSource.Listeners.Add(errors);PresentationTraceSources.DataBindingSource.Switch.Level=SourceLevels.Error;
        var hardware=new UnifiedNoHardware();var images=new List<string>();
        try {
            for(int method=0;method<4;method++) {
                var path=method<2?0:method-1;
                var vm=new MainWindowViewModel(hardware);var window=new MainWindow(vm);PrepareOffscreen(window);
                try {
                    var input=Path.Combine(output,$"input-{path}.mtproj");await new ProjectStore().SaveFileAsync(input,ModalPlotFixture.Create(path));
                    Require(await vm.OpenProjectAsync(input),vm.ErrorMessage);vm.SelectedTab=path==0?2:7;vm.CommonWorkflowStep=1;
                    if(method==1)vm.AdvancedIdentification=vm.ModalIdentificationMethods.Single(m=>m.Method==ModalIdentificationMethod.VectorFitting);
                    window.Show();await Idle();
                    var range=Descendants(window).OfType<CandidateDampingRange>().Single(c=>c.IsVisible);
                    var maximum=Descendants(range).OfType<TextBox>().Single(b=>BindingOperations.GetBinding(b,TextBox.TextProperty)?.Path.Path=="MaximumText");
                    var minimum=Descendants(range).OfType<TextBox>().Single(b=>BindingOperations.GetBinding(b,TextBox.TextProperty)?.Path.Path=="MinimumText");
                    var command=path==0?vm.RunAnalysisCommand:path==1?vm.ScanSharedAdvancedCommand:vm.ScanPolyCommand;
                    void Edit(TextBox box,string value){box.SetCurrentValue(TextBox.TextProperty,value);box.GetBindingExpression(TextBox.TextProperty)!.UpdateSource();}
                    foreach(var reversed in new[]{false,true}) {
                        Edit(minimum,reversed?"30":"0");Edit(maximum,reversed?"20":"100");await Idle();
                        Require(!command.CanExecute(null),"Invalid candidate damping range allowed");
                        Require(Validation.GetHasError(maximum) && Validation.GetHasError(minimum)==reversed,"Candidate errors did not identify the affected endpoints");
                        Require(System.Windows.Automation.AutomationProperties.GetHelpText(maximum).Length>0,"Candidate error missing accessible explanation");
                        foreach(var width in new[]{1200,760}) {
                            window.Width=width;window.Height=width==760?600:820;await Idle();range.BringIntoView();await Idle();
                            var r=maximum.TransformToAncestor(window).TransformBounds(new Rect(maximum.RenderSize));
                            Require(r.Left>=0 && r.Right<=window.ActualWidth && r.Top>=0 && r.Bottom<=window.ActualHeight,"Candidate range inaccessible");
                            var file=Path.Combine(output,$"scan-{method}-{reversed}-{width}.png");await RenderVersionWindow(window,file,width,(int)window.Height);images.Add(file);
                        }
                        Edit(maximum,"40");await Idle();
                        Require(command.CanExecute(null) && !Validation.GetHasError(minimum) && !Validation.GetHasError(maximum),"Corrected candidate range retains stale errors");
                    }
                } finally {window.DataContext=null;vm.DisposeSignals();window.Close();}
            }
            foreach(var count in new[]{1,2,4}) {
                double[]? seeds=count==1?null:Enumerable.Range(1,count).Select(i=>40d*i).ToArray();
                var model=new LocalModalBoundsModel(20,220,seeds,null);
                var dialog=new LocalModalBoundsWindow(model);PrepareOffscreen(dialog);dialog.Show();
                try {
                    var high=Descendants(dialog).OfType<TextBox>().First(b=>System.Windows.Automation.AutomationProperties.GetName(b)=="模态 1：阻尼上限百分比");
                    high.SetCurrentValue(TextBox.TextProperty,"100");high.GetBindingExpression(TextBox.TextProperty)!.UpdateSource();await Idle();
                    Require(!model.CanApply && !((Button)dialog.FindName("ApplyBounds")).IsEnabled,"Invalid local bounds allowed");
                    foreach(var size in new[]{(780,430),(580,330)}) {
                        dialog.Width=size.Item1;dialog.Height=size.Item2;await Idle();
                        var file=Path.Combine(output,$"local-{count}-{size.Item1}.png");await RenderVersionWindow(dialog,file,size.Item1,size.Item2);images.Add(file);
                    }
                    high.SetCurrentValue(TextBox.TextProperty,"40");high.GetBindingExpression(TextBox.TextProperty)!.UpdateSource();await Idle();
                    Require(model.CanApply && ((Button)dialog.FindName("ApplyBounds")).IsEnabled,"Corrected local bounds remain disabled");
                    TextBox Field(int row, string property) => Descendants(dialog).OfType<TextBox>().Single(b =>
                        ReferenceEquals(b.DataContext, model.Rows[row]) && BindingOperations.GetBinding(b, TextBox.TextProperty)?.Path.Path == property);
                    void Edit(TextBox box, string value) { box.SetCurrentValue(TextBox.TextProperty, value); box.GetBindingExpression(TextBox.TextProperty)!.UpdateSource(); }
                    var upper = Field(0, nameof(RealModalBoundRow.MaximumHz));
                    Edit(upper, count == 1 ? "230" : "65"); await Idle();
                    Require(Validation.GetHasError(upper) && !model.CanApply, "Local context must mark the offending frequency endpoint");
                    if (count > 1) Require(Validation.GetHasError(Field(1, nameof(RealModalBoundRow.MinimumHz))), "Overlap must mark both neighboring limits");
                    Require(!Validation.GetHasError(Field(0, nameof(RealModalBoundRow.MinimumDampingPercent))), "Context error marked an unrelated damping field");
                    foreach(var size in new[]{(780,430),(580,330)}) {
                        dialog.Width=size.Item1;dialog.Height=size.Item2;await Idle();
                        var apply=(Button)dialog.FindName("ApplyBounds");
                        var rect=apply.TransformToAncestor(dialog).TransformBounds(new Rect(apply.RenderSize));
                        Require(rect.Bottom<=dialog.ActualHeight && rect.Right<=dialog.ActualWidth,"Local bounds action is clipped");
                        var file=Path.Combine(output,$"local-context-{count}-{size.Item1}.png");await RenderVersionWindow(dialog,file,size.Item1,size.Item2);images.Add(file);
                    }
                    if(count>1) Edit(Field(1,nameof(RealModalBoundRow.MinimumHz)),"65"); else Edit(upper,"220");
                    await Idle();
                    Require(model.CanApply && !Validation.GetHasError(upper),"Neighbor correction did not clear both errors");
                    Require(Descendants(dialog).OfType<TextBox>().All(b=>!Validation.GetHasError(b)),"Stale field error after correction");
                    model.Reset(); await Idle(); Require(model.CanApply,"Reset did not restore valid bounds");
                } finally {dialog.DataContext=null;dialog.Close();}
            }
            for (var kind=0; kind<3; kind++)
            {
                var common=kind==2;var items=SharedModalFixture.Create(modes:kind==0?1:2);
                var file=Path.Combine(output,$"local-pending-{kind}.mtproj");
                await new ProjectStore().SaveFileAsync(file,new(items,items[0].Definition.Id,
                    sharedModal:common?SharedModalFixture.Exact(items):null));
                var vm=new MainWindowViewModel(hardware);var window=new MainWindow(vm);PrepareOffscreen(window);
                try
                {
                    Require(await vm.OpenProjectAsync(file),vm.ErrorMessage);window.Show();
                    if(common){vm.SelectedTab=7;vm.CommonWorkflowStep=2;vm.SharedSeeds="invalid";}
                    else
                    {
                        vm.AnalysisMethod=vm.AnalysisMethods[kind];vm.AnalysisMinimum="95";vm.AnalysisMaximum=kind==0?"145":"205";vm.AnalysisSeeds="120,175";
                        await vm.RunAnalysisAsync();Require(!vm.HasError,vm.ErrorMessage);vm.SelectedTab=2;vm.AnalysisMinimum="invalid";
                    }
                    await Idle();
                    var notice=Descendants(window).OfType<FitDraftNotice>().Single(n=>n.IsVisible);
                    var restore=(Button)notice.FindName("RestoreSettings");Require(restore.IsEnabled,"Recovery disabled");
                    foreach(var width in new[]{1200,760})
                    {
                        window.Width=width;window.Height=width==760?600:820;await Idle();notice.BringIntoView();await Idle();
                        var r=restore.TransformToAncestor(window).TransformBounds(new Rect(restore.RenderSize));
                        Require(r.Left>=0&&r.Right<=window.ActualWidth&&r.Top>=0&&r.Bottom<=window.ActualHeight,"Recovery button clipped");
                        var shot=Path.Combine(output,$"pending-{kind}-{width}.png");await RenderVersionWindow(window,shot,width,(int)window.Height);images.Add(shot);
                    }
                    ((System.Windows.Automation.Provider.IInvokeProvider)new System.Windows.Automation.Peers.ButtonAutomationPeer(restore)
                        .GetPattern(System.Windows.Automation.Peers.PatternInterface.Invoke)!).Invoke();await Idle();
                    Require(!notice.IsVisible&&!(common?vm.SharedLocalFitPending:vm.LocalFitPending),"Recovery notice remains visible");
                }
                finally{window.DataContext=null;vm.DisposeSignals();window.Close();}
            }
            foreach (var highCluster in new[] { false, true })
            {
                var fit = AnalyticSpectrum.GappedMultiFit(highCluster);
                var file = Path.Combine(output, $"assessment-{highCluster}.mtproj");
                await new ProjectStore().SaveFileAsync(file, new(fit.Input, null, null,
                    new(fit.MinimumFrequencyHz, fit.MaximumFrequencyHz, CurveKind.Magnitude), null, multiMode: new(fit)));
                var vm = new MainWindowViewModel(hardware); var window = new MainWindow(vm); PrepareOffscreen(window);
                try
                {
                    Require(await vm.OpenProjectAsync(file), vm.ErrorMessage); window.Show();
                    vm.AnalysisMethod = vm.AnalysisMethods[1]; vm.SelectedTab = 2;
                    await vm.AssessMultiModeAsync(); Require(!vm.HasError, vm.ErrorMessage);
                    var assessment = vm.MultiMode!.Assessment!;
                    var trimmed = assessment.Trials.Single(t => t.Kind == (highCluster ? JointTrialKind.TrimHigh : JointTrialKind.TrimLow));
                    Require(trimmed.Fit is null && trimmed.Failure!.Contains("频点") && assessment.Trials.Any(t => t.Fit is not null),
                        "Unavailable band must preserve successful trials and identify missing frequency points");
                    var incompleteCount = assessment.IncompleteCount;
                    var view = Descendants(window).OfType<ModalAnalysisView>().Single();
                    var panel = (Expander)view.FindName("LocalAssessmentPanel"); panel.IsExpanded = true;
                    foreach (var width in new[] { 1200, 760 })
                    {
                        window.Width = width; window.Height = width == 760 ? 600 : 820; await Idle();
                        var table = (DataGrid)view.FindName("ChecksTable"); table.BringIntoView(); await Idle();
                        var scroll = Descendants(table).OfType<ScrollViewer>().First(); scroll.ScrollToRightEnd(); await Idle();
                        Require(table.FrozenColumnCount == 2, "Trial identity and outcome must remain visible when scrolling");
                        var outcome = Descendants(table).OfType<TextBlock>().First(t => t.Text == "未完成" && t.IsVisible);
                        var rect = outcome.TransformToAncestor(window).TransformBounds(new Rect(outcome.RenderSize));
                        var viewport = table.TransformToAncestor(window).TransformBounds(new Rect(table.RenderSize));
                        Require(rect.Left >= viewport.Left && rect.Right <= viewport.Right && rect.Top >= viewport.Top &&
                            rect.Bottom <= Math.Min(viewport.Bottom, window.ActualHeight), "Incomplete outcome is clipped in the table viewport");
                        var shot = Path.Combine(output, $"assessment-{highCluster}-{width}.png");
                        await RenderVersionWindow(window, shot, width, (int)window.Height); images.Add(shot);
                        Require(table.Columns[0].ActualWidth >= 125 && table.Columns[1].ActualWidth >= 70,
                            "Frozen identity/status columns collapsed under star-column pressure");
                    }
                    var modes = vm.MultiMode!.Fit.Modes;
                    Require(await vm.SaveProjectAsync(file) && await vm.OpenProjectAsync(file), vm.ErrorMessage);
                    Require(vm.MultiMode!.Fit.Modes.SequenceEqual(modes) && vm.MultiChecks.Count(r => r.Outcome == "未完成") == incompleteCount,
                        "Reopening changed the fitted result or check outcome");
                }
                finally { window.DataContext = null; vm.DisposeSignals(); window.Close(); }
            }
            Require(errors.Messages.Count==0 && hardware.Calls==0,string.Join("\n",errors.Messages));
            await File.WriteAllTextAsync(Path.Combine(output,"report.json"),JsonSerializer.Serialize(new{Status="passed",HardwareCalls=hardware.Calls,BindingErrors=errors.Messages,Images=images},new JsonSerializerOptions{WriteIndented=true}));
            Console.WriteLine("Initial identification UI passed: "+output);
        }finally{PresentationTraceSources.DataBindingSource.Listeners.Remove(errors);PresentationTraceSources.DataBindingSource.Switch.Level=old;}
    }
}
