using System.Text.Json.Nodes;

namespace ModalTesting.Storage.Tests;

internal static class LegacyProjectJson
{
    // Existing corruption/old-version tests exercise the original v1–7 wire layout.
    public static JsonNode Parse(string json)
    {
        var root = JsonNode.Parse(json)!;
        var data = root["measurements"]![0]!;
        foreach (var name in new[] { "frf", "fit", "view", "acquisition", "spectral", "spectralFit", "multiMode" })
            root[name] = data[name]?.DeepClone();
        root.AsObject().Remove("measurements"); root.AsObject().Remove("selectedMeasurementId"); root["version"] = 7;
        return root;
    }
}
