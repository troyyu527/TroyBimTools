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
/// <param name="Citations">Answer to a code question: the code sections it cites (or, when nothing was found, the closest ones).</param>
public sealed record AgentEvent(
    string Kind,
    string? Text = null,
    string[]? Tools = null,
    string? Tool = null,
    string? Detail = null,
    long? Ms = null,
    bool? Failed = null,
    Citation[]? Citations = null);

/// <summary>A code section behind an answer, shown as a chip in the pane; clicking it shows <see cref="Text"/> and the source.</summary>
/// <param name="Code">"2022 NYC Building Code".</param>
/// <param name="Provision">"1011.5.2", or the section heading when the chunk has no numbered provision.</param>
/// <param name="Pages">"p. 33" or "p. 65–66".</param>
/// <param name="Source">The PDF's file name.</param>
/// <param name="Text">The chunk's text.</param>
/// <param name="ChunkId">The chunk in the index ("S022#080").</param>
public sealed record Citation(string Code, string Provision, string Pages, string Source, string Text, string ChunkId)
{
    /// <summary>The chip: "BC §1011.5.2, p. 33".</summary>
    public string Label => $"{CodeAbbreviation.Of(Code)} §{Provision}, {Pages}";
}

/// <summary>Short names for the indexed codes, as NYC writes them (BC 1011.5.2, FC 906.1).</summary>
public static class CodeAbbreviation
{
    public static string Of(string code) => code switch
    {
        _ when code.Contains("Building Code", StringComparison.OrdinalIgnoreCase) => "BC",
        _ when code.Contains("Fire Code", StringComparison.OrdinalIgnoreCase) => "FC",
        _ when code.Contains("Mechanical Code", StringComparison.OrdinalIgnoreCase) => "MC",
        _ when code.Contains("Plumbing Code", StringComparison.OrdinalIgnoreCase) => "PC",
        _ when code.Contains("Fuel Gas Code", StringComparison.OrdinalIgnoreCase) => "FGC",
        _ when code.Contains("Energy Conservation Code", StringComparison.OrdinalIgnoreCase) => "ECC",
        _ when code.Contains("Administrative Code", StringComparison.OrdinalIgnoreCase) => "AC",
        _ when code.Contains("Uniform Code", StringComparison.OrdinalIgnoreCase) => "NYS",
        _ => code,
    };
}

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
