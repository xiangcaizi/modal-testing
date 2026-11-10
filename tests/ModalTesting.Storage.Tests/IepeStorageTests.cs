using System.Text;
using System.Text.Json.Nodes;
using ModalTesting.Core.Acquisition;
using ModalTesting.Core.Models;
using ModalTesting.Core.Signals;
using ModalTesting.Storage.Projects;
using ModalTesting.Storage.Signals;

namespace ModalTesting.Storage.Tests;

public sealed class IepeStorageTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "modal-iepe-" + Guid.NewGuid().ToString("N"));
    public IepeStorageTests() => Directory.CreateDirectory(directory);
    private static SignalSetup Setup()
    {
        var setup = SignalSetup.VoltagePair();
        return new(setup.Id, 2, setup.Channels.Select((c, i) => c with
        { InputChannel = $"Dev1/ai{i}", Input = new(InputCoupling.AC, i == 0 ? .0021 : 0) }).ToArray());
    }
    [Fact]
    public async Task PoweredRawRecordingRoundtripsAndCannotBeDisguisedAsVersion3()
    {
        var setup = Setup(); var path = Path.Combine(directory, "powered.mtsignal");
        var header = new SignalHeader(Guid.NewGuid(), DateTimeOffset.UtcNow, SignalOrigin.Hardware, "fixture", "test", 4096, 4096,
            [new("F", "Dev1/ai0", "V", "AC", 10, .0021), new("A", "Dev1/ai1", "V", "AC", 10, 0)]).WithSetup(setup);
        await using (var writer = await SignalFileWriter.CreateAsync(path, header))
        {
            await writer.AppendAsync(new RawVoltageBlock(0, 2, [.001, .002, .003, .004]));
            await writer.CompleteAsync(new(2, DateTimeOffset.UtcNow, SignalCompletion.Stopped, "fixture"));
        }
        using (var reader = await SignalFileReader.OpenAsync(path))
        {
            Assert.Equal(setup.Channels, reader.Header.Configuration!.Setup.Channels);
            Assert.Equal(.0021, reader.Header.Channels[0].ExcitationAmps);
            Assert.Equal(new[] { .002, .004 }, await reader.ReadChannelAsync(1, 0, 2));
        }
        var bytes = await File.ReadAllBytesAsync(path); Assert.Equal("MTSIG004", Encoding.ASCII.GetString(bytes, 0, 8));
        bytes[7] = (byte)'3'; await File.WriteAllBytesAsync(path, bytes);
        await Assert.ThrowsAsync<FormatException>(() => SignalFileReader.OpenAsync(path));
    }
    [Fact]
    public async Task ProjectRetainsPerChannelConditioningAndRejectsDowngrade()
    {
        var setup = Setup(); var empty = new ModalProject(null, null, null, null, null); var store = new ProjectStore();
        var path = Path.Combine(directory, "powered.mtproj");
        await store.SaveFileAsync(path, new ModalProject(empty.Measurements, empty.SelectedMeasurementId, signalSetup: setup));
        Assert.Equal(setup.Channels, (await store.ReadFileAsync(path)).SignalSetup!.Channels);
        var json = JsonNode.Parse(await File.ReadAllTextAsync(path))!; json["version"] = 16;
        await File.WriteAllTextAsync(path, json.ToJsonString());
        await Assert.ThrowsAsync<FormatException>(() => store.ReadFileAsync(path));
    }
    public void Dispose() => Directory.Delete(directory, true);
}
