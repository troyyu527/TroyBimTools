using System.Text.Json;
using System.Text.Json.Serialization;

namespace RevitBimAiAgent.Protocol;

/// <summary>
/// One message on the pipe between the add-in and the Agent Host. <see cref="Type"/> says what it is
/// (<see cref="MessageTypes"/>); <see cref="Id"/> pairs a request with its answer.
/// </summary>
public sealed record PipeMessage
{
    public required string Type { get; init; }

    public string Id { get; init; } = "";

    /// <summary>The tool's name (tool_call), or the connecting host's role (hello).</summary>
    public string? Name { get; init; }

    /// <summary>Tool arguments or result, chat text, hello details; JSON so the pipe needs no per-tool types.</summary>
    public JsonElement? Body { get; init; }

    /// <summary>Set instead of a result when the request failed; a message meant for the user.</summary>
    public string? Error { get; init; }

    /// <summary>Camel-case JSON, the same on both sides.</summary>
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static JsonElement ToBody<T>(T value) => JsonSerializer.SerializeToElement(value, Json);

    /// <summary>The body as <typeparamref name="T"/>; throws when there is none.</summary>
    public T BodyAs<T>() =>
        Body is { } body ? body.Deserialize<T>(Json) ?? throw new JsonException($"Empty {typeof(T).Name}") : throw new JsonException($"{Type} has no body");
}
