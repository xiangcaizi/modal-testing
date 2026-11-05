using System.Numerics;
using ModalTesting.Core.Models;
using ModalTesting.Core.Units;
using ModalTesting.TestSupport;

namespace ModalTesting.Core.Tests;
public sealed class SharedModalTests
{
    [Theory]
    [InlineData("unconfirmed")] [InlineData("one")] [InlineData("duplicate-id")] [InlineData("unknown")]
    [InlineData("reference")] [InlineData("reference-position")] [InlineData("axis")] [InlineData("duplicate-point")]
    [InlineData("grid")] [InlineData("quantity")] [InlineData("missing")] [InlineData("seeds")]
    public void UnsupportedInputsAreRejectedBeforeFitting(string defect)
    {
        var items = SharedModalFixture.Create(); var d = items[1].Definition; var data = items[1].Data;
        switch (defect)
        {
            case "one": items = items.Take(1).ToArray(); break;
            case "duplicate-id": items[1] = items[0]; break;
            case "unknown": d = new(d.Id, d.Name, new("P2"), d.Excitation); break;
            case "reference": d = new(d.Id, d.Name, d.Response, new("F2", MeasurementDirection.PositiveZ)); break;
            case "reference-position": d = new(d.Id, d.Name, d.Response, new("F1", MeasurementDirection.PositiveZ, 1, 0, 0)); break;
            case "axis": d = new(d.Id, d.Name, new("P2", MeasurementDirection.PositiveX), d.Excitation); break;
            case "duplicate-point": d = new(d.Id, d.Name, new("p1", MeasurementDirection.NegativeZ), d.Excitation); break;
            case "grid": data = new(new FrequencyResponse(data.Frf!.Samples.Where((_, i) => i != 30), FrfUnit.MetresPerNewton, UnitOrigin.FileHeader, "grid"), view: data.View); break;
            case "quantity": data = new(new FrequencyResponse(data.Frf!.Samples, FrfUnit.AccelerationPerNewton, UnitOrigin.FileHeader, "quantity"), view: data.View); break;
            case "missing": data = new(); break;
        }
        if (items.Length > 1 && defect != "duplicate-id") items[1] = new(d, data);
        Assert.Throws<ArgumentException>(() => new SharedModalInput(items, MultiModeSource.ImportedFrf, 95, 205, defect == "seeds" ? [175, 120] : [120, 175], defect != "unconfirmed"));
    }
    [Fact]
    public void CapturedH1MetadataMustMatchDeclaredPointAndDirection()
    {
        var items = SharedModalFixture.Create(spectral: true); var d = items[2].Definition;
        items[2] = new(new(d.Id, d.Name, new("P3", MeasurementDirection.PositiveZ), d.Excitation), items[2].Data);
        Assert.Throws<ArgumentException>(() => SharedModalFixture.Input(items, spectral: true));
    }
    [Theory] [InlineData(false)] [InlineData(true)]
    public void H1GapsAndDifferentProcessingOptionsAreRejected(bool gap)
    {
        var items = SharedModalFixture.Create(spectral: true); var data = items[1].Data;
        var options = gap ? data.SpectralOptions : new ModalTesting.Core.Acquisition.SpectralOptions(removePreTriggerMean: false);
        var densities = data.Spectra!.Bins.Select((b, k) => gap && k == 120 ? new ModalTesting.Core.Acquisition.SpectralDensity(0, 0, Complex.Zero) : b.Density);
        items[1] = new(items[1].Definition, new(acquisition: data.Acquisition, spectralOptions: options, spectra: new(data.Acquisition!, options, densities)));
        Assert.Throws<ArgumentException>(() => SharedModalFixture.Input(items, spectral: true));
    }
    [Fact]
    public void DirectionCorrectionKeepsRawReconstructionAndStableAnchor()
    {
        var items = SharedModalFixture.Create(); var r = SharedModalFixture.Exact(items);
        Assert.True(r.Channels[2].Coefficients[0] < 0); Assert.Equal(1, r.Shapes[0].Components[2]);
        Assert.Equal(items[1].Definition.Id, r.Shapes[1].AnchorMeasurementId);
        Assert.Equal(-1, r.Shapes[1].Components[3]); Assert.InRange(r.RelativeError, 0, 1e-14);
        Assert.True(r.Input.Matches(items.Reverse()));
        var d = items[0].Definition; items[0] = new(new(d.Id, d.Name + " changed", d.Response, d.Excitation), items[0].Data);
        Assert.False(r.Input.Matches(items)); Assert.Throws<ArgumentException>(() => new ModalProject(items, d.Id, sharedModal: r));
    }
    [Fact]
    public void ModeAbsentAtAllPointsCannotProduceNormalizedShape()
    {
        var input = SharedModalFixture.Input();
        Assert.Throws<ArgumentException>(() => new SharedModalResult(input, [new(120, .02), new(175, .025)],
            Enumerable.Range(0, 5).Select(p => new[] { SharedModalFixture.Coefficient(p, 0), 0 }), Enumerable.Repeat(Complex.Zero, 5)));
    }
}
