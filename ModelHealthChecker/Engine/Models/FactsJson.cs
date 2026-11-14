using System.Text.Json;

namespace ModelHealthChecker.Engine.Models;

/// <summary>JSON format of fact snapshots, shared by the writer (in Revit) and the unit tests.</summary>
public static class FactsJson
{
    public static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static string Serialize(ModelFacts facts) => JsonSerializer.Serialize(facts, Options);

    public static ModelFacts Deserialize(string json) =>
        JsonSerializer.Deserialize<ModelFacts>(json, Options)
        ?? throw new JsonException("The snapshot is empty.");
}
