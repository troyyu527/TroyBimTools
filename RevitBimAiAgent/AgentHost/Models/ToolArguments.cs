using System.Text.Json;

namespace RevitBimAiAgent.AgentHost.Models;

/// <summary>
/// Checks a model's tool call against the tool's JSON schema before it runs: required arguments present, no
/// unknown ones, simple types right. What it finds goes back to the model for one retry. Pure.
/// </summary>
public static class ToolArguments
{
    /// <summary>The problems with <paramref name="arguments"/>; empty when the call may run.</summary>
    public static List<string> Problems(JsonElement schema, IDictionary<string, object?>? arguments)
    {
        var problems = new List<string>();
        Dictionary<string, JsonElement> given = (arguments ?? new Dictionary<string, object?>())
            .Where(a => a.Value is not null)
            .ToDictionary(a => a.Key, a => a.Value is JsonElement json ? json : JsonSerializer.SerializeToElement(a.Value), StringComparer.Ordinal);
        // A model may send an explicit null for an optional argument: same as leaving it out
        foreach (string key in given.Where(g => g.Value.ValueKind == JsonValueKind.Null).Select(g => g.Key).ToList())
        {
            given.Remove(key);
        }

        Dictionary<string, JsonElement> properties = schema.TryGetProperty("properties", out JsonElement props) && props.ValueKind == JsonValueKind.Object
            ? props.EnumerateObject().ToDictionary(p => p.Name, p => p.Value, StringComparer.Ordinal)
            : [];

        if (schema.TryGetProperty("required", out JsonElement required) && required.ValueKind == JsonValueKind.Array)
        {
            foreach (string name in required.EnumerateArray().Select(r => r.GetString()!).Where(name => !given.ContainsKey(name)))
            {
                problems.Add($"\"{name}\" is required.");
            }
        }

        foreach ((string name, JsonElement value) in given)
        {
            if (!properties.TryGetValue(name, out JsonElement property))
            {
                problems.Add($"\"{name}\" is not an argument of this tool (it takes: {string.Join(", ", properties.Keys)}).");
            }
            else if (!Fits(property, value))
            {
                problems.Add($"\"{name}\" must be {Describe(property)}.");
            }
        }

        return problems;
    }

    private static bool Fits(JsonElement property, JsonElement value)
    {
        string[] types = TypesOf(property);
        if (types.Length > 0 && !types.Any(type => IsType(type, value)))
        {
            return false;
        }

        if (value.ValueKind == JsonValueKind.Array && property.TryGetProperty("items", out JsonElement items))
        {
            return value.EnumerateArray().All(item => Fits(items, item));
        }

        return true;
    }

    private static bool IsType(string type, JsonElement value) => type switch
    {
        "string" => value.ValueKind == JsonValueKind.String,
        "integer" => value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out _),
        "number" => value.ValueKind == JsonValueKind.Number,
        "boolean" => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
        "array" => value.ValueKind == JsonValueKind.Array,
        "object" => value.ValueKind == JsonValueKind.Object,
        "null" => value.ValueKind == JsonValueKind.Null,
        _ => true,
    };

    private static string[] TypesOf(JsonElement property) =>
        !property.TryGetProperty("type", out JsonElement type) ? []
        : type.ValueKind == JsonValueKind.String ? [type.GetString()!]
        : type.ValueKind == JsonValueKind.Array ? type.EnumerateArray().Select(t => t.GetString()!).ToArray()
        : [];

    private static string Describe(JsonElement property)
    {
        string[] types = TypesOf(property).Where(t => t != "null").ToArray();
        string kind = types.Length == 0 ? "a value" : string.Join(" or ", types.Select(t => t switch { "integer" => "an integer", "array" => "an array", _ => "a " + t }));
        return kind == "an array" && property.TryGetProperty("items", out JsonElement items) && TypesOf(items) is [string item]
            ? $"an array of {item}s"
            : kind;
    }
}
