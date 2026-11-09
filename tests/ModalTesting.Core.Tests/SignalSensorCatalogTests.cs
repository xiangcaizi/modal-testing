using ModalTesting.Core.Signals;
namespace ModalTesting.Core.Tests;
public sealed class SignalSensorCatalogTests
{
    private static SignalSensorSnapshot Sensor() => new(Guid.NewGuid(), Guid.NewGuid(), "三轴计", "A", "001", "X", 1,
        new(SignalSensorKind.Acceleration, 100, SignalSensitivityUnit.MillivoltsPerG, SignalOutputUnit.G));
    [Fact] public void UnboundComponentsAreImmutableAndKeepIndependentCalibration()
    {
        var x = Sensor(); var y = x with { ComponentId = Guid.NewGuid(), Component = "Y", Calibration = x.Calibration with { Sensitivity = 120 } };
        var inputs = new[] { x, y }; var catalog = new SignalSensorCatalog(inputs); inputs[0] = y;
        var updated = catalog.Merge([x with { Name = "新名称", CalibrationRevision = 2, Calibration = x.Calibration with { Sensitivity = 101 } }]);
        Assert.Equal(x, catalog.Components[0]); Assert.All(updated.Components, c => Assert.Equal("新名称", c.Name));
        Assert.Equal(2, updated.Components[0].CalibrationRevision); Assert.Equal(1, updated.Components[1].CalibrationRevision);
        Assert.Equal(120, updated.Components[1].Calibration.Sensitivity); Assert.Equal(y.ComponentId, updated.Components[1].ComponentId);
    }
    [Theory] [InlineData("duplicate")] [InlineData("identity")] [InlineData("calibration")] [InlineData("zero")]
    public void AmbiguousCatalogsAreRejected(string defect)
    {
        var first = Sensor(); var next = first with { ComponentId = Guid.NewGuid(), Component = "Y" };
        next = defect switch { "duplicate" => first, "identity" => next with { Name = "另一名称" }, "calibration" => next with { Calibration = first.Calibration with { Sensitivity = 0 } }, _ => next with { CalibrationRevision = 0 } };
        Assert.Throws<ArgumentException>(() => new SignalSensorCatalog([first, next]));
    }
    [Fact] public void BindingsMustMatchTheExactCurrentCatalogSnapshot()
    {
        var sensor = Sensor(); var setup = SignalSetup.VoltagePair();
        setup = new(setup.Id, 2, [setup.Channels[0] with { Sensor = sensor }, setup.Channels[1]]);
        Assert.Throws<ArgumentException>(() => SignalSensorCatalog.Empty.ValidateBindings(setup));
        new SignalSensorCatalog([sensor]).ValidateBindings(setup);
        Assert.Throws<ArgumentException>(() => new SignalSensorCatalog([sensor with { CalibrationRevision = 2 }]).ValidateBindings(setup));
    }
}
