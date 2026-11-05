using ModalTesting.Core.Models;

namespace ModalTesting.Core.Tests;

public sealed class MeasurementTests
{
    [Fact]
    public void UnrecordedGeometryStaysUnknownAndCollectionIsDefensivelyCopied()
    {
        var a = new Measurement(MeasurementDefinition.Unspecified("A"), new());
        var b = new Measurement(MeasurementDefinition.Unspecified("B"), new());
        var items = new[] { a, b }; var project = new ModalProject(items, b.Definition.Id);
        items[1] = a;
        Assert.Same(b, project.SelectedMeasurement); Assert.Same(b, project.Measurements[1]);
        Assert.Null(a.Definition.Response.XMetres); Assert.Equal(MeasurementDirection.Unknown, a.Definition.Response.Direction);
        Assert.Throws<ArgumentException>(() => new ModalProject([a, a], a.Definition.Id));
        var duplicateName = new Measurement(MeasurementDefinition.Unspecified("a"), new());
        Assert.Throws<ArgumentException>(() => new ModalProject([a, duplicateName], a.Definition.Id));
        Assert.Throws<ArgumentException>(() => new ModalProject([a], b.Definition.Id));
        Assert.Throws<ArgumentException>(() => new ModalProject([], a.Definition.Id));
        Assert.Throws<ArgumentException>(() => new ModalProject(Enumerable.Range(0, 129).Select(i =>
            new Measurement(MeasurementDefinition.Unspecified(i.ToString()), new())), a.Definition.Id));
    }

    [Fact]
    public void InvalidGeometryAndIdentityCannotEnterAMeasurement()
    {
        foreach (var point in new[] { new MeasurementPoint("P", XMetres: 1), new("P", XMetres: double.NaN, YMetres: 0, ZMetres: 0),
            new("P", (MeasurementDirection)99), new("P\n2"), new(" P") })
            Assert.Throws<ArgumentException>(() => new MeasurementDefinition(Guid.NewGuid(), "A", point, new("")));
        Assert.Throws<ArgumentException>(() => new MeasurementDefinition(Guid.Empty, "A", new(""), new("")));
        Assert.Throws<ArgumentException>(() => new MeasurementDefinition(Guid.NewGuid(), " ", new(""), new("")));
        var d = new MeasurementDefinition(Guid.NewGuid(), "A", new("P", MeasurementDirection.NegativeZ, -1, 0, 2), new("F"));
        Assert.Equal(-1, d.Response.XMetres); Assert.Null(d.Excitation.XMetres);
    }
}
