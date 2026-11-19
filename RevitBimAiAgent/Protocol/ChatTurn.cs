namespace RevitBimAiAgent.Protocol;

/// <summary>The user's message from the pane (add-in → host, a <see cref="MessageTypes.Chat"/> body).</summary>
/// <param name="ConversationId">Turns with the same id share the conversation (a reply to a clarifying question continues it).</param>
/// <param name="Text">What the user typed.</param>
public sealed record ChatTurn(string ConversationId, string Text);

/// <summary>
/// One step of the agent's work, streamed to the pane while it answers (<see cref="MessageTypes.ChatEvent"/>) and
/// written to the trace. <see cref="Kind"/> is one of <see cref="AgentEventKinds"/>.
/// </summary>
/// <param name="Text">The route's reason, a piece of the streamed answer, the final answer or question, or the error.</param>
/// <param name="Tools">Route: the tools offered to the model.</param>
/// <param name="Tool">Tool call or result: the tool's name.</param>
/// <param name="Detail">Tool call: its arguments (JSON); tool result: the result (JSON, shortened).</param>
/// <param name="Ms">How long the step took.</param>
/// <param name="Failed">Tool result: the tool reported an error, or its arguments were invalid.</param>
public sealed record AgentEvent(
    string Kind,
    string? Text = null,
    string[]? Tools = null,
    string? Tool = null,
    string? Detail = null,
    long? Ms = null,
    bool? Failed = null);

/// <summary>The kinds of <see cref="AgentEvent"/>. A turn ends with exactly one of answer, question or error.</summary>
public static class AgentEventKinds
{
    /// <summary>The router's decision: Text = the intent, Tools = the shortlist.</summary>
    public const string Route = "route";

    public const string ToolCall = "tool_call";

    public const string ToolResult = "tool_result";

    /// <summary>A piece of the answer as the model writes it.</summary>
    public const string Delta = "delta";

    public const string Answer = "answer";

    /// <summary>The turn ends with a clarifying question; the user's reply continues the conversation.</summary>
    public const string Question = "question";

    public const string Error = "error";

    public static bool EndsTurn(string kind) => kind is Answer or Question or Error;
}

/// <summary>The models installed in Ollama (never downloaded) and the one the pane's agent uses.</summary>
public sealed record ModelList(string[] Installed, string Current);
