using System.IO;
using System.Text.Json;

namespace ParameterSyncPro.Models;

/// <summary>Reads and writes ModelFacts as JSON (indented, camelCase).</summary>
public static class FactsJson
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static string Serialize(ModelFacts facts) => JsonSerializer.Serialize(facts, Options);

    /// <summary>Parses a snapshot; a different schema version is refused, so old files can't be misread.</summary>
    public static ModelFacts Deserialize(string json)
    {
        ModelFacts facts = JsonSerializer.Deserialize<ModelFacts>(json, Options)
            ?? throw new InvalidDataException("The snapshot is empty.");
        if (facts.SchemaVersion != ModelFacts.CurrentSchema)
        {
            throw new InvalidDataException($"Snapshot schema {facts.SchemaVersion}; this code reads schema {ModelFacts.CurrentSchema}.");
        }

        return facts;
    }
}
