using ModalTesting.Core.Models;
using ModalTesting.TestSupport;

namespace ModalTesting.Core.Tests;
public sealed class StructureGeometryTests
{
    private static StructureGeometry Chain(Measurement[] items) => new(Enumerable.Range(0, items.Length - 1).Select(i => new StructureEdge(items[i].Definition.Id, items[i + 1].Definition.Id)));
    [Theory] [InlineData("self")] [InlineData("empty-id")] [InlineData("duplicate")] [InlineData("reverse-duplicate")]
    [InlineData("missing")] [InlineData("coordinates")] [InlineData("same-position")] [InlineData("huge")] [InlineData("null-edge")]
    public void InvalidConnectionsCannotBeCommitted(string defect)
    {
        var items = SharedModalFixture.Create(); var a = items[0].Definition; var b = items[1].Definition;
        var edge = new StructureEdge(a.Id, b.Id); StructureEdge[] edges = [edge];
        switch (defect)
        {
            case "self": edges = [new(a.Id, a.Id)]; break;
            case "empty-id": edges = [new(Guid.Empty, b.Id)]; break;
            case "duplicate": edges = [edge, edge]; break;
            case "reverse-duplicate": edges = [edge, new(b.Id, a.Id)]; break;
            case "missing": edges = [new(a.Id, Guid.NewGuid())]; break;
            case "coordinates": b = new(b.Id, b.Name, new("P2", MeasurementDirection.PositiveZ), b.Excitation); break;
            case "same-position": b = new(b.Id, b.Name, a.Response with { Code = "P2" }, b.Excitation); break;
            case "huge": b = new(b.Id, b.Name, b.Response with { XMetres = 1e20 }, b.Excitation); break;
            case "null-edge": edges = [null!]; break;
        }
        items[1] = new(b, items[1].Data);
        Assert.Throws<ArgumentException>(() => new ModalProject(items, a.Id, structure: new(edges)));
    }
    [Theory] [InlineData(MeasurementDirection.PositiveX, MeasurementDirection.NegativeX, "X")]
    [InlineData(MeasurementDirection.PositiveY, MeasurementDirection.NegativeY, "Y")]
    [InlineData(MeasurementDirection.PositiveZ, MeasurementDirection.NegativeZ, "Z")]
    public void FramesApplyCorrectedComponentsOnceAlongMeasuredAxis(MeasurementDirection positive, MeasurementDirection negative, string axis)
    {
        var items = SharedModalFixture.Create();
        for (var i = 0; i < items.Length; i++)
        { var d = items[i].Definition; items[i] = new(new(d.Id, d.Name, d.Response with { Direction = i == 2 ? negative : positive }, d.Excitation), items[i].Data); }
        var scene = new StructureModeScene(Chain(items), items, SharedModalFixture.Exact(items), 2);
        var pos = scene.Frame(0, .15); var zero = scene.Frame(90, .15); var neg = scene.Frame(180, .15);
        Assert.Equal(axis, scene.Axis); Assert.Equal(.8, scene.Span, 12);
        for (var i = 0; i < 5; i++)
        {
            var p = scene.Nodes[i].Position; var expected = .8 * .15 * SharedModalFixture.Shape(i, 1);
            var delta = axis == "X" ? pos[i].X - p.X : axis == "Y" ? pos[i].Y - p.Y : pos[i].Z - p.Z;
            Assert.Equal(expected, delta, 12);
            Assert.Equal(2 * p.X, pos[i].X + neg[i].X, 12); Assert.Equal(2 * p.Y, pos[i].Y + neg[i].Y, 12); Assert.Equal(2 * p.Z, pos[i].Z + neg[i].Z, 12);
            Assert.Equal(p.X, zero[i].X, 12); Assert.Equal(p.Y, zero[i].Y, 12); Assert.Equal(p.Z, zero[i].Z, 12);
        }
        Assert.Equal(scene.Frame(0, .15), scene.Frame(360, .15));
        Assert.Equal(scene.Nodes.Select(n => n.Position), scene.Frame(180, 0));
    }
    [Fact]
    public void OnlyExplicitEdgesAndTheirEndpointsAreUsedRegardlessOfPointOrder()
    {
        var items = SharedModalFixture.Create(); var g = new StructureGeometry([new(items[0].Definition.Id, items[3].Definition.Id)]);
        Assert.Equal(2, g.Nodes(items).Count); Assert.Single(g.Edges);
        var forward = new StructureModeScene(g, items, SharedModalFixture.Exact(items), 1);
        var reverse = new StructureModeScene(g, items.Reverse(), SharedModalFixture.Exact(items), 1);
        Assert.Equal(forward.Frame(45, .2).Reverse(), reverse.Frame(45, .2));
    }
    [Fact]
    public void MissingModalEndpointsAreNotAssumedFixedAndStaleResultsAreRejected()
    {
        var items = SharedModalFixture.Create(); var result = SharedModalFixture.Exact(items);
        var extra = new Measurement(new(Guid.NewGuid(), "extra", new("P6", MeasurementDirection.PositiveZ, 1.2, 0, 0), items[0].Definition.Excitation), new());
        Assert.Throws<ArgumentException>(() => new StructureModeScene(new([new(items[0].Definition.Id, extra.Definition.Id)]), [.. items, extra], result, 1));
        var old = items[0]; items[0] = new(new(old.Definition.Id, "renamed", old.Definition.Response, old.Definition.Excitation), old.Data);
        Assert.Throws<ArgumentException>(() => new StructureModeScene(Chain(items), items, result, 1));
    }
    [Fact]
    public void ProjectionsPreserveSignsAndDisplayParametersAreBounded()
    {
        var p = new Position3(1, 2, 3);
        Assert.Equal(new Position2(1, 2), StructureModeScene.Project(p, StructureProjection.XY));
        Assert.Equal(new Position2(1, 3), StructureModeScene.Project(p, StructureProjection.XZ));
        Assert.Equal(new Position2(2, 3), StructureModeScene.Project(p, StructureProjection.YZ));
        var iso = StructureModeScene.Project(p, StructureProjection.Isometric);
        Assert.Equal(-1 / Math.Sqrt(2), iso.X, 12); Assert.Equal(-3 / Math.Sqrt(6) + 3 * Math.Sqrt(2d / 3), iso.Y, 12);
        var items = SharedModalFixture.Create(); var scene = new StructureModeScene(Chain(items), items, SharedModalFixture.Exact(items), 1);
        Assert.Throws<ArgumentException>(() => scene.Frame(double.NaN, .15)); Assert.Throws<ArgumentException>(() => scene.Frame(0, .51));
        Assert.Throws<ArgumentException>(() => new StructureModeScene(Chain(items), items, SharedModalFixture.Exact(items), 3));
        Assert.Throws<ArgumentException>(() => new StructureModeScene(StructureGeometry.Empty, items, SharedModalFixture.Exact(items), 1));
    }
}
