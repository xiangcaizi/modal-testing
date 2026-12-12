using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;

namespace ModalTesting.Integration.Tests;

public sealed class LocalBoundsContextWorkflowTests
{
    [Theory]
    [InlineData("MinimumHz", "10", "20")]
    [InlineData("MaximumHz", "230", "220")]
    [InlineData("MinimumHz", "80", "初始频率")]
    [InlineData("MaximumHz", "80", "初始频率")]
    [InlineData("MinimumDampingPercent", "20", "阻尼")]
    public void LocalContextErrorsMarkTheResponsibleField(string property, string invalid, string expected)
    {
        var editor = new LocalModalBoundsModel(20, 220, [80, 160], null);
        var row = editor.Rows[0]; var field = typeof(RealModalBoundRow).GetProperty(property)!;
        var before = field.GetValue(row);
        field.SetValue(row, invalid);
        Assert.False(editor.CanApply);
        var error = Assert.Single(row.GetErrors(property).Cast<string>());
        Assert.Contains(expected, error);
        Assert.Contains("第 1 阶", error);
        field.SetValue(row, before);
        Assert.True(editor.CanApply);
        Assert.All(editor.Rows, r => Assert.False(r.HasErrors));
    }

    [Fact]
    public void NeighborEditsRefreshBothOverlappingEndpointsAndClearThemTogether()
    {
        var editor = new LocalModalBoundsModel(20, 220, [80, 160], null);
        var left = editor.Rows[0]; var right = editor.Rows[1];
        var notifications = new List<string?>(); right.ErrorsChanged += (_, e) => notifications.Add(e.PropertyName);
        left.MaximumHz = "130";
        Assert.Contains(nameof(right.MinimumHz), notifications);
        Assert.Contains("第 2 阶", Assert.Single(left.GetErrors(nameof(left.MaximumHz)).Cast<string>()));
        Assert.Contains("第 1 阶", Assert.Single(right.GetErrors(nameof(right.MinimumHz)).Cast<string>()));
        Assert.False(left.GetErrors(nameof(left.MinimumHz)).Cast<string>().Any());
        Assert.False(right.GetErrors(nameof(right.MaximumHz)).Cast<string>().Any());
        right.MinimumHz = "130";
        Assert.True(editor.CanApply); Assert.False(left.HasErrors); Assert.False(right.HasErrors);
    }

    [Fact]
    public void EqualInitialBoundsAreMarkedButRefinementFixedParametersRemainAllowed()
    {
        var editor = new LocalModalBoundsModel(20, 220, null, null);
        var row = editor.Rows[0]; row.MinimumHz = row.MaximumHz;
        Assert.False(editor.CanApply); Assert.True(row.HasErrors);
        Assert.NotEmpty(row.GetErrors(nameof(row.MinimumHz)).Cast<string>());
        Assert.NotEmpty(row.GetErrors(nameof(row.MaximumHz)).Cast<string>());
        var refinement = new RealModalBoundRow(1, new("pole", 80, 80, .02, .02), () => { });
        Assert.False(refinement.HasErrors); refinement.Read();
        editor.Reset(); Assert.True(editor.CanApply); Assert.All(editor.Rows, r => Assert.False(r.HasErrors));
    }
}
