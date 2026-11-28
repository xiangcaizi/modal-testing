using System.Globalization;
using System.IO;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;

namespace ModalTesting.Integration.Tests;

public sealed class RefinementInputPrecisionWorkflowTests
{
    [Fact]
    public void NarrowSearchRangeDoesNotBecomeFixedWhenDisplayed()
    {
        var bounds = new RealModalBounds("pole", 27.250000000011, 27.250000000019, .012345678901231, .012345678901239);
        var row = new RealModalBoundRow(4, bounds, () => { });
        var restored = row.Read();
        Assert.Equal(bounds.MinimumFrequencyHz, restored.MinimumFrequencyHz);
        Assert.Equal(bounds.MaximumFrequencyHz, restored.MaximumFrequencyHz);
        Assert.True(restored.MinimumFrequencyHz < restored.MaximumFrequencyHz);
        Assert.True(restored.MinimumDampingRatio < restored.MaximumDampingRatio);
    }

    [Fact]
    public void InvalidBoundaryTextNamesBothModeAndField()
    {
        foreach (var (property, label) in new[] { ("MinimumHz", "频率下限"), ("MaximumHz", "频率上限"),
            ("MinimumDampingPercent", "阻尼下限"), ("MaximumDampingPercent", "阻尼上限") })
        {
            var row = new RealModalBoundRow(4, new("pole", 20, 40, .001, .1), () => { });
            typeof(RealModalBoundRow).GetProperty(property)!.SetValue(row, "NaN");
            var error = Assert.Throws<ArgumentException>(() => row.Read()).Message;
            Assert.Contains("第 4 阶", error); Assert.Contains(label, error);
        }
    }

    [Theory][InlineData(.199, "19.9")][InlineData(.0001, "0.01")][InlineData(.35, "35")]
    [InlineData(1.234567890123456E-40, null)][InlineData(1.234567890123456E-27, null)]
    public void DampingPercentStaysReadableAndPreservesPrecision(double damping, string? text)
    {
        var row = new RealModalBoundRow(1, new("pole", 20, 40, damping, damping), () => { });
        if (text is not null) Assert.Equal(text, row.MinimumDampingPercent);
        var parsed = row.Read();
        Assert.Equal(parsed.MinimumDampingRatio, parsed.MaximumDampingRatio);
        Assert.InRange(Math.Abs(damping - parsed.MinimumDampingRatio), 0, 2 * Math.Abs(Math.BitIncrement(damping) - damping));
    }

    internal static void Narrow(RealModalBoundRow row, double frequency)
    {
        row.MinimumHz = (frequency + .000000000011).ToString("R", CultureInfo.InvariantCulture);
        row.MaximumHz = (frequency + .000000000019).ToString("R", CultureInfo.InvariantCulture);
        row.MinimumDampingPercent = "1.2345678901231"; row.MaximumDampingPercent = "1.2345678901239";
    }
    internal static void SameRange(RealModalBounds expected, RealModalBounds actual)
    {
        Assert.Equal(expected.MinimumFrequencyHz, actual.MinimumFrequencyHz);
        Assert.Equal(expected.MaximumFrequencyHz, actual.MaximumFrequencyHz);
        Assert.True(actual.MinimumFrequencyHz < actual.MaximumFrequencyHz);
        Assert.True(actual.MinimumDampingRatio < actual.MaximumDampingRatio);
        Assert.InRange(Math.Abs(expected.MinimumDampingRatio - actual.MinimumDampingRatio), 0, 2 * Math.Abs(Math.BitIncrement(expected.MinimumDampingRatio) - expected.MinimumDampingRatio));
        Assert.InRange(Math.Abs(expected.MaximumDampingRatio - actual.MaximumDampingRatio), 0, 2 * Math.Abs(Math.BitIncrement(expected.MaximumDampingRatio) - expected.MaximumDampingRatio));
    }
}

public sealed partial class RealModalWorkflowTests
{
    [Theory][InlineData(false)][InlineData(true)]
    public async Task SingleNarrowBoundsSurviveCalculationReopenAndRecovery(bool real)
    {
        var vm = await Prepare();
        IReadOnlyList<RealModalBoundRow> Rows() => real ? vm.RealModalBoundRows : vm.ComplexBoundRows;
        bool Pending() => real ? vm.RealModalSettingsPending : vm.ComplexSettingsPending;
        RefinementInputPrecisionWorkflowTests.Narrow(Rows()[0], 27.25); var expected = Rows()[0].Read();
        if (real) await vm.FitRealModalAsync(); else await vm.RefineSingleAsync(SharedRefinementWeighting.EqualChannel);
        Assert.False(vm.HasError, vm.ErrorMessage);
        RefinementInputPrecisionWorkflowTests.SameRange(expected, Rows()[0].Read()); Assert.False(Pending());
        Assert.True(await vm.SaveProjectAsync(PathOf("precision.mtproj")), vm.ErrorMessage);
        Assert.True(await vm.OpenProjectAsync(PathOf("precision.mtproj")), vm.ErrorMessage);
        RefinementInputPrecisionWorkflowTests.SameRange(expected, Rows()[0].Read()); Assert.False(Pending());
        var result = vm.AdvancedModal; Assert.True(await vm.ExportCurrentModalParametersAsync(PathOf("before.csv")), vm.ErrorMessage);
        Rows()[0].MaximumHz = (expected.MaximumFrequencyHz + .00000000001).ToString("R", CultureInfo.InvariantCulture);
        Assert.True(Pending()); Assert.True(real ? vm.RestoreRealSettings() : vm.RestoreComplexSettings());
        Rows()[0].MaximumHz = Rows()[0].MinimumHz;
        Assert.True(Pending()); Assert.True(real ? vm.RestoreRealSettings() : vm.RestoreComplexSettings());
        RefinementInputPrecisionWorkflowTests.SameRange(expected, Rows()[0].Read()); Assert.False(Pending());
        Rows()[0].MaximumDampingPercent = Rows()[0].MinimumDampingPercent;
        Assert.True(Pending()); Assert.True(real ? vm.RestoreRealSettings() : vm.RestoreComplexSettings());
        Assert.Same(result, vm.AdvancedModal); Assert.False(vm.IsDirty);
        Assert.True(await vm.ExportCurrentModalParametersAsync(PathOf("after.csv")), vm.ErrorMessage);
        Assert.Equal(await File.ReadAllTextAsync(PathOf("before.csv")), await File.ReadAllTextAsync(PathOf("after.csv")));
        vm.DisposeSignals();
    }

    [Theory][InlineData(false)][InlineData(true)]
    public async Task SingleInvalidRefinementDefaultsIdentifyTheFieldAndKeepResults(bool real)
    {
        var vm = await Prepare(); if (real) await vm.FitRealModalAsync(); else await vm.RefineSingleAsync(SharedRefinementWeighting.EqualChannel);
        Assert.False(vm.HasError, vm.ErrorMessage); await vm.SaveProjectAsync(PathOf("saved.mtproj")); var result = vm.AdvancedModal;
        var busy = false; vm.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(vm.IsBusy) && vm.IsBusy) busy = true; };
        foreach (var (suffix, label) in new[] { ("FrequencyPercent", "默认频率偏移"), ("MinimumDampingPercent", "默认阻尼下限"), ("MaximumDampingPercent", "默认阻尼上限") })
        {
            var property = typeof(MainWindowViewModel).GetProperty((real ? "Real" : "Complex") + suffix)!;
            var old = property.GetValue(vm); property.SetValue(vm, "unfinished");
            var error = real ? vm.RealModalSearchError : vm.ComplexSearchError; Assert.Contains(label, error);
            Assert.False((real ? vm.FitRealModalCommand : vm.FitComplexModalCommand).CanExecute(null));
            if (real) await vm.FitRealModalAsync(); else await vm.RefineSingleAsync(SharedRefinementWeighting.EqualChannel);
            Assert.Contains(error, vm.ErrorMessage); Assert.False(busy); Assert.Same(result, vm.AdvancedModal); Assert.False(vm.IsDirty);
            property.SetValue(vm, old); Assert.True((real ? vm.FitRealModalCommand : vm.FitComplexModalCommand).CanExecute(null));
        }
        vm.DisposeSignals();
    }
}

public sealed partial class CommonSearchWorkflowTests
{
    [Theory][InlineData(false)][InlineData(true)]
    public async Task CommonNarrowBoundsSurviveCalculationReopenAndRecovery(bool matrix)
    {
        var vm = await Open(matrix); var editor = matrix ? vm.MatrixSearch : vm.SharedSearch;
        RefinementInputPrecisionWorkflowTests.Narrow(editor.Rows[0], matrix ? 27.25 : 70); var expected = editor.Rows[0].Read();
        await Fit(vm, matrix); Assert.False(vm.HasError, vm.ErrorMessage);
        RefinementInputPrecisionWorkflowTests.SameRange(expected, editor.Rows[0].Read()); Assert.False(editor.SettingsPending);
        Assert.True(await vm.SaveProjectAsync(PathFor("precision.mtproj")), vm.ErrorMessage);
        Assert.True(await vm.OpenProjectAsync(PathFor("precision.mtproj")), vm.ErrorMessage);
        editor = matrix ? vm.MatrixSearch : vm.SharedSearch;
        RefinementInputPrecisionWorkflowTests.SameRange(expected, editor.Rows[0].Read()); Assert.False(editor.SettingsPending);
        var result = vm.CommonCurrent; Assert.True(vm.PrepareCommonExport());
        Assert.True(await vm.ExportResultsAsync(PathFor("before.csv")), vm.ErrorMessage);
        editor.Rows[0].MaximumHz = (expected.MaximumFrequencyHz + .00000000001).ToString("R", CultureInfo.InvariantCulture);
        Assert.True(editor.SettingsPending); Assert.True(editor.RestoreApplied());
        editor.Rows[0].MaximumHz = editor.Rows[0].MinimumHz;
        Assert.True(editor.SettingsPending); Assert.True(editor.RestoreApplied());
        RefinementInputPrecisionWorkflowTests.SameRange(expected, editor.Rows[0].Read()); Assert.False(editor.SettingsPending);
        editor.Rows[0].MaximumDampingPercent = editor.Rows[0].MinimumDampingPercent;
        Assert.True(editor.SettingsPending); Assert.True(editor.RestoreApplied());
        Assert.Same(result, vm.CommonCurrent); Assert.False(vm.IsDirty);
        Assert.True(await vm.ExportResultsAsync(PathFor("after.csv")), vm.ErrorMessage);
        Assert.Equal(await File.ReadAllTextAsync(PathFor("before.csv")), await File.ReadAllTextAsync(PathFor("after.csv")));
        vm.DisposeSignals();
    }

    [Theory][InlineData(false)][InlineData(true)]
    public async Task CommonInvalidRefinementDefaultsIdentifyTheFieldAndKeepResults(bool matrix)
    {
        var vm = await Open(matrix); await Fit(vm, matrix); Assert.False(vm.HasError, vm.ErrorMessage);
        await vm.SaveProjectAsync(PathFor("saved.mtproj")); var result = vm.CommonCurrent; var editor = matrix ? vm.MatrixSearch : vm.SharedSearch;
        var busy = false; vm.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(vm.IsBusy) && vm.IsBusy) busy = true; };
        foreach (var (propertyName, label) in new[] { ("FrequencyPercent", "默认频率偏移"), ("MinimumDampingPercent", "默认阻尼下限"), ("MaximumDampingPercent", "默认阻尼上限") })
        {
            var property = typeof(CommonSearchEditor).GetProperty(propertyName)!; var old = property.GetValue(editor); property.SetValue(editor, "unfinished");
            var error = editor.Error; Assert.Contains(label, error);
            Assert.False((matrix ? vm.FitMatrixDynamicsCommand : vm.RefineSharedEqualCommand).CanExecute(null));
            await Fit(vm, matrix); Assert.Contains(error, vm.ErrorMessage); Assert.False(busy); Assert.Same(result, vm.CommonCurrent); Assert.False(vm.IsDirty);
            property.SetValue(editor, old); Assert.True((matrix ? vm.FitMatrixDynamicsCommand : vm.RefineSharedEqualCommand).CanExecute(null));
        }
        vm.DisposeSignals();
    }
}
