using ModalTesting.Desktop.ViewModels;

namespace ModalTesting.Integration.Tests;

public sealed partial class RealModalWorkflowTests
{
    [Theory][InlineData(false)][InlineData(true)]
    public async Task SingleCandidateFilterKeepsCheckedAndFocusedRowsVisible(bool allOrders)
    {
        var vm = await Prepare(); var result = vm.AdvancedModal;
        var checkedRow = vm.AdvancedRows.First(); var focus = vm.AdvancedRows.Last();
        checkedRow.Included = true; focus.Included = false; vm.AdvancedCandidate = focus;
        vm.SingleCandidateAllOrders = allOrders; vm.SingleCandidateFilter = "待复核";
        Assert.Same(focus, vm.AdvancedCandidate); Assert.Contains(focus, vm.FilteredSingleCandidateRows);
        Assert.Contains(checkedRow, vm.FilteredSingleCandidateRows);
        Assert.All(vm.FilteredSingleCandidateRows, r => Assert.True(r.Included || ReferenceEquals(r, focus) || r.SingleState == "待复核"));
        Assert.Same(result, vm.AdvancedModal); vm.DisposeSignals();
    }
}

public sealed partial class CommonSearchWorkflowTests
{
    [Theory][InlineData(false)][InlineData(true)]
    public async Task CommonCandidateFilterKeepsCheckedAndFocusedRowsVisible(bool allOrders)
    {
        var vm = await Open(false); var result = vm.AdvancedSharedModal;
        var checkedRow = vm.SharedAdvancedRows.First();
        var filter = vm.SharedCandidateFilters.First(f => f != "全部" && f != checkedRow.CombinedState);
        var focus = vm.SharedAdvancedRows.Last(r => r != checkedRow && r.CombinedState != filter);
        checkedRow.Included = true; focus.Included = false; vm.SharedCandidate = focus;
        vm.SharedCandidateAllOrders = allOrders; vm.SharedCandidateFilter = filter;
        Assert.Same(focus, vm.SharedCandidate); Assert.Contains(focus, vm.FilteredSharedAdvancedRows);
        Assert.Contains(checkedRow, vm.FilteredSharedAdvancedRows);
        Assert.All(vm.FilteredSharedAdvancedRows, r => Assert.True(r.Included || ReferenceEquals(r, focus) || r.CombinedState == filter));
        await vm.AssessSharedConsistencyAsync(); Assert.False(vm.HasError, vm.ErrorMessage);
        Assert.Equal(filter, vm.SharedCandidateFilter); Assert.Equal(focus.Pole.Key, vm.SharedCandidate!.Pole.Key);
        Assert.Contains(vm.SharedCandidate, vm.FilteredSharedAdvancedRows);
        Assert.Equal(result!.Scan.Selected, vm.AdvancedSharedModal!.Scan.Selected);
        vm.DisposeSignals();
    }

    [Theory][InlineData("noise")][InlineData("mac")][InlineData("error")]
    public async Task CommonCandidatePolicyEditsNotifyBeforeApplyingAndRestoreOnReopen(string setting)
    {
        var vm = await Open(false); var result = vm.AdvancedSharedModal!;
        var oldNoise = vm.SharedCandidateNoiseConfirmed; var oldMac = vm.SharedMinimumMac; var oldError = vm.SharedMaximumOrderError;
        var changed = new List<string?>(); vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        void Edit()
        {
            if (setting == "noise") vm.SharedCandidateNoiseConfirmed = !oldNoise;
            else if (setting == "mac") vm.SharedMinimumMac = "0.8";
            else vm.SharedMaximumOrderError = "20";
        }
        Edit();
        Assert.True(vm.SharedCandidatePolicyPending);
        Assert.Contains(nameof(vm.SharedConsistencyOverview), changed);
        Assert.Contains("待重新评估", vm.SharedConsistencyOverview); Assert.Same(result, vm.AdvancedSharedModal); Assert.False(vm.IsDirty);
        vm.SharedCandidateNoiseConfirmed = oldNoise; vm.SharedMinimumMac = oldMac; vm.SharedMaximumOrderError = oldError;
        Assert.DoesNotContain("待重新评估", vm.SharedConsistencyOverview);
        Assert.False(vm.SharedCandidatePolicyPending);
        Edit(); await vm.AssessSharedConsistencyAsync(new(true)); Assert.Same(result, vm.AdvancedSharedModal);
        Assert.Contains("待重新评估", vm.SharedConsistencyOverview);
        Assert.True(await vm.SaveProjectAsync(PathFor("pending-policy.mtproj")), vm.ErrorMessage);
        Assert.True(await vm.OpenProjectAsync(PathFor("pending-policy.mtproj")), vm.ErrorMessage);
        Assert.DoesNotContain("待重新评估", vm.SharedConsistencyOverview);
        Assert.Equal(oldNoise, vm.SharedCandidateNoiseConfirmed); Assert.Equal(oldMac, vm.SharedMinimumMac); Assert.Equal(oldError, vm.SharedMaximumOrderError);
        Edit(); await vm.AssessSharedConsistencyAsync(); Assert.False(vm.HasError, vm.ErrorMessage);
        Assert.DoesNotContain("待重新评估", vm.SharedConsistencyOverview);
        Assert.Equal(result.Scan.Selected, vm.AdvancedSharedModal!.Scan.Selected);
        vm.DisposeSignals();
    }
}
