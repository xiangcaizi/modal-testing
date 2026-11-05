using System.Numerics;
using ModalTesting.Core.Models;
using ModalTesting.Core.Units;

namespace ModalTesting.Core.Tests;

public class ModalProjectTests
{
    private static FrequencyResponse Frf() => new(Enumerable.Range(1, 21).Select(f => new FrfSample(f, Complex.One)),
        FrfUnit.MetresPerNewton, UnitOrigin.FileHeader, "source");

    [Fact]
    public void RequiresValidViewBoundToDataAndValidSelectedMode()
    {
        var frf = Frf();
        var view = new FrfViewState(1, 21, CurveKind.Magnitude);
        Assert.Throws<ArgumentException>(() => new ModalProject(frf, null, null, null, null));
        Assert.Throws<ArgumentException>(() => new ModalProject(null, null, null, view, null));
        foreach (var invalid in new[] { view with { MinimumHz = double.NaN }, view with { MaximumHz = 22 },
            view with { Curve = (CurveKind)99 }, view with { MinimumHz = 1.1, MaximumHz = 1.2 } })
            Assert.Throws<ArgumentException>(() => new ModalProject(frf, null, null, invalid, null));
        Assert.Throws<ArgumentException>(() => new ModalProject(frf, null, null, view, 1));
    }

    [Fact]
    public void FitMustBelongToTheSameInputInstance()
    {
        var frf = Frf();
        var fit = new SingleModeFitResult(frf, 1, 21, 10, .02, 1, Complex.Zero, 0, 0, frf.Samples, []);
        Assert.Throws<ArgumentException>(() => new ModalProject(Frf(), null, fit, new FrfViewState(1, 21, CurveKind.Real), null));
        var project = new ModalProject(frf, null, fit, new FrfViewState(1, 21, CurveKind.Real), null);
        Assert.Same(fit, project.Fit);
    }
}
