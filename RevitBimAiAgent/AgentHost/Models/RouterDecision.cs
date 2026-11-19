using System.Text.Json;
using System.Text.Json.Serialization;

namespace RevitBimAiAgent.AgentHost.Models;

/// <summary>What the user wants, as the router sees it. Decides which tools the agent loop is offered.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<Intent>))]
public enum Intent
{
    /// <summary>A question about the model: counts, parameters, levels, types, views.</summary>
    Read,

    /// <summary>Select, zoom to, isolate or show elements again.</summary>
    ViewAction,

    /// <summary>Create, change or delete something in the model (Step 4).</summary>
    Change,

    /// <summary>What a building code says (Step 5).</summary>
    CodeQuestion,

    /// <summary>Check the model against a code rule (Steps 6–7).</summary>
    CodeCheck,

    /// <summary>Run the Model Health Checker (Step 6).</summary>
    HealthCheck,

    /// <summary>Greetings, thanks, "what can you do".</summary>
    ChitChat,

    /// <summary>Nothing to do with Revit or building codes.</summary>
    OutOfScope,
}

/// <summary>
/// The router's answer: the intent, the tools it expects to need (only a hint: <see cref="ToolCatalog"/> keeps
/// those its intent allows), and, when the request can't be done as asked, a clarifying question.
/// </summary>
public sealed record RouterDecision(Intent Intent, string[] Tools, bool NeedsClarification, string? Question)
{
    /// <summary>When the router's output can't be read: treat it as a read question with the default read tools.</summary>
    public static RouterDecision Fallback { get; } = new(Intent.Read, [], false, null);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>The JSON schema the router must answer in (Ollama's structured output).</summary>
    public static JsonElement Schema { get; } = JsonDocument.Parse($$"""
        {
          "type": "object",
          "properties": {
            "intent": { "type": "string", "enum": [{{string.Join(", ", Enum.GetNames<Intent>().Select(n => $"\"{n}\""))}}] },
            "tools": { "type": "array", "items": { "type": "string" } },
            "needsClarification": { "type": "boolean" },
            "question": { "type": ["string", "null"] }
          },
          "required": ["intent", "tools", "needsClarification", "question"]
        }
        """).RootElement.Clone();

    /// <summary>The router's JSON, or null when it isn't a decision (bad JSON, unknown intent, a question missing).</summary>
    public static RouterDecision? Parse(string text)
    {
        try
        {
            RouterDecision? decision = JsonSerializer.Deserialize<RouterDecision>(StripFence(text), Json);
            if (decision is null || !Enum.IsDefined(decision.Intent))
            {
                return null;
            }

            decision = decision with { Tools = decision.Tools ?? [], Question = string.IsNullOrWhiteSpace(decision.Question) ? null : decision.Question.Trim() };
            // A clarification without a question can't be asked: go on without it
            return decision.NeedsClarification && decision.Question is null ? decision with { NeedsClarification = false } : decision;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Some models wrap JSON in ```json fences even with a schema.</summary>
    private static string StripFence(string text)
    {
        string trimmed = text.Trim();
        if (!trimmed.StartsWith("```", StringComparison.Ordinal))
        {
            return trimmed;
        }

        int start = trimmed.IndexOf('\n');
        int end = trimmed.LastIndexOf("```", StringComparison.Ordinal);
        return start > 0 && end > start ? trimmed[(start + 1)..end] : trimmed;
    }
}
