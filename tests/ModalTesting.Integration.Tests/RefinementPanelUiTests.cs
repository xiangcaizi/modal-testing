using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Threading;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Desktop.Views;
using ModalTesting.Storage.Projects;
using ModalTesting.TestSupport;
namespace ModalTesting.Integration.Tests;
public sealed partial class SignalWorkflowTests
{
    [Fact]
    public Task RefinementDetailsExpandAndVisibleTextBoxesReallyEditTheirOwnSettings()=>OnDispatcher(async()=>
    {
        using var files=new Files();var hardware=new NoHardware();var vm=new MainWindowViewModel(hardware);
        var view=new ModalAnalysisView {DataContext=vm};
        try
        {
            await new ProjectStore().SaveFileAsync(files.Path("input.mtproj"),RealModalFixture.Project(RealModalFixture.Create(true)));
            Assert.True(await vm.OpenProjectAsync(files.Path("input.mtproj")),vm.ErrorMessage);
            await vm.FitRealModalAsync();await vm.RefineSingleAsync(SharedRefinementWeighting.EqualChannel);Assert.False(vm.HasError,vm.ErrorMessage);
            foreach(var real in new[]{true,false,true})
            {
                ((TabItem)view.FindName(real?"RealDynamicsPanel":"SingleRefinementPanel")).IsSelected=true;
                Layout(view);await Dispatcher.Yield(DispatcherPriority.DataBind);
                var panel=real?(FrameworkElement)RefinementVisuals(view).OfType<RealModalPanel>().Single():RefinementVisuals(view).OfType<ComplexModalSettingsPanel>().Single();
                var editor=RefinementVisuals(panel).OfType<ModalBoundsEditor>().Single();
                var text=RefinementVisuals(editor).OfType<TextBox>().First(t=>BindingOperations.GetBinding(t,TextBox.TextProperty)?.Path.Path=="MaximumDampingPercent");
                var parent=VisualTreeHelper.GetParent(text);while(parent is not DataGridRow && parent is not null)parent=VisualTreeHelper.GetParent(parent);
                Assert.True(parent is DataGridRow row && row.ActualHeight>=text.ActualHeight+10,"Text editor is clipped by the grid row.");
                Assert.True(text.IsEnabled);text.SetCurrentValue(TextBox.TextProperty,real?"42":"43");text.GetBindingExpression(TextBox.TextProperty)!.UpdateSource();
                Assert.Equal(real?"42":"43",(real?vm.RealModalBoundRows:vm.ComplexBoundRows)[0].MaximumDampingPercent);
                var details=real?(Expander)((RealModalPanel)panel).FindName("AppliedDetails"):(Expander)view.FindName("ComplexAppliedDetails");
                for(var i=0;i<3;i++){details.IsExpanded=true;Layout(view);await Dispatcher.Yield(DispatcherPriority.DataBind);Assert.NotEmpty(RefinementVisuals(details).OfType<TextBlock>());details.IsExpanded=false;Layout(view);}
            }
            Assert.Equal(0,hardware.OpenCalls);
        }
        finally{view.DataContext=null;vm.DisposeSignals();}
    });
    private static IEnumerable<DependencyObject> RefinementVisuals(DependencyObject parent)
    {
        for(var i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++){var child=VisualTreeHelper.GetChild(parent,i);yield return child;foreach(var nested in RefinementVisuals(child))yield return nested;}
    }
}
