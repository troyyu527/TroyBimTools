using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.Extensions.AI;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using RevitBimAiAgent.AgentHost.Models;
using RevitBimAiAgent.Protocol;

namespace RevitBimAiAgent.AgentHost.Services;

/// <summary>
/// The techniques the agent uses, each switchable for Step 8's comparison: the tool shortlist per intent (else every
/// tool is offered), the router's JSON schema (else JSON asked for in the prompt only), and Revit's context block in the
/// prompts (else none). All on in the product.
/// </summary>
public sealed record AgentTechniques(bool Shortlist = true, bool RouterSchema = true, bool Context = true)
{
    public static AgentTechniques Default { get; } = new();

    public override string ToString() =>
        this == Default ? "all on" : string.Join(", ", new[] { Shortlist ? null : "no shortlist", RouterSchema ? null : "no router schema", Context ? null : "no context" }.OfType<string>());
}

/// <summary>
/// Answers the user's turns. Each turn: the router picks the intent and the tool shortlist (or asks a clarifying
/// question); then the loop lets the model call those tools (through our MCP server) at most
/// <see cref="MaxToolCalls"/> times, checks every call's arguments first (one retry), and streams the answer.
/// Every step is an <see cref="AgentEvent"/>, for the pane and the trace.
/// </summary>
public sealed class AgentRunner
{
    public const int MaxToolCalls = 6;

    /// <summary>Earlier turns (question and answer) the model sees; the 8K context holds no more with the tools.</summary>
    public const int HistoryTurns = 6;

    /// <summary>A tool result longer than this is shortened in the pane and the trace (the model gets all of it).</summary>
    public const int DetailLength = 1000;

    /// <summary>Sent once when the model's reply is empty.</summary>
    /// <summary>Sent once when a code answer cites no section although the search returned chunks.</summary>
    public const string CiteNudge =
        "Answer again from the search results, citing the code, section and page (as given in \"cite\") for each requirement; " +
        "if they don't answer the question, say it is not found in the indexed codes.";

    /// <summary>The trace step that reports the citation check of a code answer.</summary>
    public const string CitationCheckStep = "citation_check";

    public const string EmptyAnswerNudge ="Your reply was empty. Use the tools to find what I asked, then answer.";

    /// <summary>Arguments in the pane and the trace as written: 36" stays 36\", not 36".</summary>
    private static readonly JsonSerializerOptions TraceJson = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly IReadOnlyList<AIFunction> _tools;
    private readonly TraceLog? _trace;
    private readonly HostLog? _log;
    private readonly ConcurrentDictionary<string, Conversation> _conversations = new(StringComparer.Ordinal);

    /// <param name="chat">The model, without automatic tool calls: this loop runs them.</param>
    /// <param name="tools">All our MCP tools; each turn offers only its shortlist.</param>
    public AgentRunner(IChatClient chat, IReadOnlyList<AIFunction> tools, TraceLog? trace = null, HostLog? log = null)
    {
        Chat = chat;
        _tools = tools;
        _trace = trace;
        _log = log;
    }

    /// <summary>Step 8: switches techniques off for the comparison.</summary>
    public AgentTechniques Techniques { get; init; } = AgentTechniques.Default;

    /// <summary>The model; the pane's model picker switches it between turns (conversations go on with the new one).</summary>
    public IChatClient Chat { get; set; }

    /// <summary>
    /// The turn's steps; the last is an answer, a question or an error (a Stop ends it with the error "Stopped.").
    /// Revit's state comes in <paramref name="context"/>, so the model knows the view and selection without a call.
    /// </summary>
    public async IAsyncEnumerable<AgentEvent> RunAsync(ChatTurn turn, RevitContext context, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        Conversation conversation = _conversations.GetOrAdd(turn.ConversationId, _ => new Conversation());
        int number = Interlocked.Increment(ref conversation.Turns);
        var events = Channel.CreateUnbounded<AgentEvent>();

        ValueTask Emit(AgentEvent agentEvent)
        {
            _trace?.Write(turn.ConversationId, number, agentEvent);
            return events.Writer.WriteAsync(agentEvent, CancellationToken.None);
        }

        Task work = Task.Run(async () =>
        {
            try
            {
                await RunTurnAsync(conversation, turn.Text, context, Emit, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                _log?.Info("Turn stopped by the user");
                await Emit(new AgentEvent(AgentEventKinds.Error, "Stopped.")).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _log?.Error("Turn failed", ex);
                await Emit(new AgentEvent(AgentEventKinds.Error, ErrorText(ex))).ConfigureAwait(false);
            }
            finally
            {
                events.Writer.Complete();
            }
        }, CancellationToken.None);

        // The producer always completes the channel (also when stopped), so the reader needs no token
        await foreach (AgentEvent agentEvent in events.Reader.ReadAllAsync(CancellationToken.None).ConfigureAwait(false))
        {
            yield return agentEvent;
        }

        await work.ConfigureAwait(false);
    }

    private async Task RunTurnAsync(Conversation conversation, string text, RevitContext revit, Func<AgentEvent, ValueTask> emit, CancellationToken cancellationToken)
    {
        _log?.Info($"User: {text}");
        string context = Techniques.Context ? ContextBuilder.Build(revit) : "";
        conversation.History.Add(new ChatMessage(ChatRole.User, text));
        List<ChatMessage> history = conversation.Recent();

        var clock = Stopwatch.StartNew();
        (RouterDecision decision, bool parsed) = await new Router(Chat, Techniques.RouterSchema).RouteAsync(context, history, cancellationToken).ConfigureAwait(false);
        string[] shortlist = Techniques.Shortlist || ToolCatalog.Allowed(decision.Intent).Count == 0 ? ToolCatalog.Shortlist(decision, ScopeHint.From(text)) : [.. _tools.Select(t => t.Name)];
        string route = parsed ? decision.Intent.ToString() : $"{decision.Intent} (the router's answer was unreadable; default route)";
        await emit(new AgentEvent(AgentEventKinds.Route, route, shortlist, Ms: clock.ElapsedMilliseconds)).ConfigureAwait(false);
        _log?.Info($"Route: {route}; tools {string.Join(", ", shortlist)} ({clock.ElapsedMilliseconds} ms)");

        AgentEvent last;
        if (decision.NeedsClarification)
        {
            last = new AgentEvent(AgentEventKinds.Question, decision.Question);
        }
        else if (ToolCatalog.FixedAnswer(decision.Intent) is { } fixedAnswer)
        {
            last = new AgentEvent(AgentEventKinds.Answer, fixedAnswer);
        }
        else if (decision.Intent == Intent.CodeQuestion)
        {
            // The answer is checked before the user sees it, so it isn't streamed
            var code = new CodeTurn();
            AgentEvent answer = await LoopAsync(context, history, shortlist, emit, ScopeHint.From(text), code, cancellationToken).ConfigureAwait(false);
            last = Checked(answer, code);
            if (answer.Kind != AgentEventKinds.Error)
            {
                // The trace shows what the check saw, also when it replaced the answer
                string cited = string.Join(", ", CitationCheck.Sections(answer.Text ?? ""));
                string detail = last.Text == answer.Text
                    ? $"Kept: cites {(cited.Length == 0 ? "nothing" : cited)}, all retrieved."
                    : $"Replaced: cites {(cited.Length == 0 ? "nothing" : cited)}; {code.Hits.Count} chunks retrieved. The model wrote: {answer.Text}";
                await emit(new AgentEvent(AgentEventKinds.ToolResult, Tool: CitationCheckStep, Detail: detail, Failed: last.Text != answer.Text)).ConfigureAwait(false);
            }
        }
        else if (decision.Intent == Intent.CodeCheck)
        {
            // Pass or fail comes from the check tools; an answer that drops a failure or cites another rule is replaced by their summary
            var code = new CodeTurn { IsCheck = true };
            AgentEvent answer = await LoopAsync(context, history, shortlist, emit, ScopeHint.From(text), code, cancellationToken).ConfigureAwait(false);
            last = CheckedReport(answer, code);
            if (answer.Kind != AgentEventKinds.Error && code.Reports.Count > 0)
            {
                bool kept = last.Text == answer.Text;
                await emit(new AgentEvent(AgentEventKinds.ToolResult, Tool: CitationCheckStep,
                    Detail: kept ? "Kept: names every failing element and cites only the rules applied." : $"Replaced by the checks' summary. The model wrote: {answer.Text}",
                    Failed: !kept)).ConfigureAwait(false);
            }
        }
        else
        {
            last = await LoopAsync(context, history, shortlist, emit, ScopeHint.From(text), null, cancellationToken).ConfigureAwait(false);
        }

        if (last.Kind != AgentEventKinds.Error)
        {
            conversation.History.Add(new ChatMessage(ChatRole.Assistant, last.Text));
        }

        _log?.Info($"{last.Kind}: {last.Text}");
        await emit(last).ConfigureAwait(false);
    }

    /// <summary>
    /// A code question's answer: kept when every section and page it cites was retrieved in this turn, else
    /// "Not found in the indexed codes" with the closest sections (<see cref="CitationCheck"/>). A missing index says so.
    /// </summary>
    internal static AgentEvent Checked(AgentEvent last, CodeTurn code)
    {
        if (last.Kind == AgentEventKinds.Error)
        {
            return last;
        }

        if (code.Hits.Count == 0 && code.Problem is { } problem)
        {
            return new AgentEvent(AgentEventKinds.Answer, problem);
        }

        // A clarifying question ("Which occupancy group?") cites nothing and stays a question
        if (last.Kind == AgentEventKinds.Question && CitationCheck.Sections(last.Text ?? "").Count == 0)
        {
            return last;
        }

        CitationResult result = CitationCheck.Check(last.Text ?? "", code.Hits);
        string kind = result.Ok ? last.Kind : AgentEventKinds.Answer;
        return new AgentEvent(kind, result.Text, Citations: [.. result.Citations]);
    }

    /// <summary>
    /// A code check's answer: kept when it names every failing element and cites only the rules the checks applied;
    /// else the checks' own summary. Either way the chips are the rules' sections.
    /// </summary>
    internal static AgentEvent CheckedReport(AgentEvent last, CodeTurn code)
    {
        if (last.Kind == AgentEventKinds.Error || code.Reports.Count == 0)
        {
            return code.Reports.Count == 0 && code.Hits.Count > 0 ? Checked(last, code) : last;
        }

        List<CodeRule> applied = CodeRules.All.Where(r => code.Reports.Any(p => p.Citations.Contains(r.Cite))).ToList();
        List<CodeChunk> rules = [.. applied.Select(r => r.AsChunk()), .. applied.Select(r => r.BasisChunk()).OfType<CodeChunk>()];
        List<string> failing = code.Reports.SelectMany(r => r.Elements).Where(e => !e.Pass).Select(e => e.Name).ToList();
        string text = last.Text ?? "";
        CitationResult cited = CitationCheck.Check(text, [.. rules, .. code.Hits]);
        bool ok = last.Kind == AgentEventKinds.Answer
            && cited.Unknown.Count == 0
            && (failing.Count == 0 || cited.Ok)
            && failing.All(name => text.Contains(name, StringComparison.OrdinalIgnoreCase));
        Citation[] chips = [.. rules.DistinctBy(r => r.Id).Select(r => r.ToCitation())];
        return ok
            ? new AgentEvent(AgentEventKinds.Answer, text, Citations: chips)
            : new AgentEvent(AgentEventKinds.Answer, string.Join(" ", code.Reports.Select(r => r.Summary)), Citations: chips);
    }

    /// <summary>The tool loop; returns the turn's last event (not yet emitted).</summary>
    /// <param name="code">A code question: collects what search_code returned, and the answer isn't streamed.</param>
    /// <param name="scopeHint">The scope the user's words name (<see cref="ScopeHint"/>): set on every call of a tool that takes a scope.</param>
    private async Task<AgentEvent> LoopAsync(string context, List<ChatMessage> history, string[] shortlist, Func<AgentEvent, ValueTask> emit, string? scopeHint, CodeTurn? code, CancellationToken cancellationToken)
    {
        List<AIFunction> offered = _tools.Where(t => shortlist.Contains(t.Name)).ToList();
        List<ChatMessage> messages = [new(ChatRole.System, SystemPrompts.Agent(context)), .. history];
        int calls = 0;
        bool retried = false, nudged = false, citeNudged = false;
        string? lastFailure = null;

        // Each round is one model call; past the limit the model is offered no tools, so it has to answer
        for (int round = 0; round <= MaxToolCalls + 1; round++)
        {
            bool toolsLeft = calls < MaxToolCalls;
            var options = new ChatOptions { Temperature = 0, Tools = toolsLeft && offered.Count > 0 ? [.. offered] : null };
            var updates = new List<ChatResponseUpdate>();
            var answer = new StringBuilder();
            await foreach (ChatResponseUpdate update in Chat.GetStreamingResponseAsync(messages, options, cancellationToken).ConfigureAwait(false))
            {
                updates.Add(update);
                foreach (TextContent piece in update.Contents.OfType<TextContent>().Where(t => !string.IsNullOrEmpty(t.Text)))
                {
                    answer.Append(piece.Text);
                    if (code is null)
                    {
                        await emit(new AgentEvent(AgentEventKinds.Delta, piece.Text)).ConfigureAwait(false);
                    }
                }
            }

            // OllamaSharp ends the stream quietly when cancelled: a cut-off text must not pass as the answer (Step 3, in Revit)
            cancellationToken.ThrowIfCancellationRequested();
            ChatResponse response = updates.ToChatResponse();
            List<FunctionCallContent> requested = response.Messages.SelectMany(m => m.Contents).OfType<FunctionCallContent>().ToList();
            if (requested.Count == 0)
            {
                string final = answer.ToString().Trim();
                // qwen3:8b sometimes answers nothing at all (Step 3: "What are the Marks of the doors on level L1 - Block 35?",
                // every time at temperature 0); one nudge gets it going
                if (final.Length == 0 && !nudged)
                {
                    nudged = true;
                    messages.Add(new ChatMessage(ChatRole.User, EmptyAnswerNudge));
                    continue;
                }

                // qwen3:8b sometimes answers a code question from the chunks without citing any section (Step 5 probe:
                // "When do I need a work permit?"); one reminder, before the citation check would discard the answer
                if (code is { IsCheck: false, Hits.Count: > 0 } && !citeNudged && !final.EndsWith('?') && CitationCheck.Sections(final).Count == 0
                    && !final.Contains("not found", StringComparison.OrdinalIgnoreCase))
                {
                    citeNudged = true;
                    messages.Add(new ChatMessage(ChatRole.Assistant, final));
                    messages.Add(new ChatMessage(ChatRole.User, CiteNudge));
                    continue;
                }

                // After a failed tool qwen3:8b may go quiet even when nudged (in Revit: "no level 5th Floor"): the user
                // then sees what failed instead of a bare "no answer"
                if (final.Length == 0 && lastFailure is not null)
                {
                    return new AgentEvent(AgentEventKinds.Question, $"{lastFailure} Please say which to use, or rephrase the request.");
                }

                return final.Length == 0 ? new AgentEvent(AgentEventKinds.Error, "The model gave no answer. Try asking again.")
                    : final.EndsWith('?') && !EndsWithOffer(final) ? new AgentEvent(AgentEventKinds.Question, final)
                    : new AgentEvent(AgentEventKinds.Answer, final);
            }

            messages.AddRange(response.Messages);
            foreach (FunctionCallContent call in requested)
            {
                if (scopeHint is not null && offered.FirstOrDefault(t => t.Name == call.Name) is { } scoped
                    && scoped.JsonSchema.TryGetProperty("properties", out JsonElement properties) && properties.TryGetProperty("scope", out _))
                {
                    call.Arguments ??= new Dictionary<string, object?>();
                    call.Arguments["scope"] = scopeHint;
                }

                string arguments = JsonSerializer.Serialize(call.Arguments ?? new Dictionary<string, object?>(), TraceJson);
                await emit(new AgentEvent(AgentEventKinds.ToolCall, Tool: call.Name, Detail: arguments)).ConfigureAwait(false);
                string result;
                bool failed;
                long ms = 0;
                AIFunction? tool = offered.FirstOrDefault(t => t.Name == call.Name);
                List<string> problems = tool is null
                    ? [$"\"{call.Name}\" isn't available for this request; use one of: {string.Join(", ", offered.Select(t => t.Name))}."]
                    : ToolArguments.Problems(tool.JsonSchema, call.Arguments);

                if (calls >= MaxToolCalls)
                {
                    (result, failed) = ($"Not run: the limit of {MaxToolCalls} tool calls per answer is reached. Answer from the results you have.", true);
                }
                else if (problems.Count > 0)
                {
                    if (retried)
                    {
                        await emit(new AgentEvent(AgentEventKinds.ToolResult, Tool: call.Name, Detail: string.Join(" ", problems), Failed: true)).ConfigureAwait(false);
                        return new AgentEvent(AgentEventKinds.Error,
                            $"The model called {call.Name} with invalid arguments again ({string.Join(" ", problems)}). Try rephrasing the request, or another model.");
                    }

                    retried = true;
                    (result, failed) = ($"Invalid arguments, not run: {string.Join(" ", problems)} Correct the call.", true);
                }
                else
                {
                    calls++;
                    var clock = Stopwatch.StartNew();
                    (result, failed) = await InvokeAsync(tool!, call, cancellationToken).ConfigureAwait(false);
                    ms = clock.ElapsedMilliseconds;
                }

                if (code is not null && call.Name is ToolNames.SearchCode or ToolNames.CheckStairs or ToolNames.CheckDoors or ToolNames.CheckTurningSpace or ToolNames.CheckDoorClearance)
                {
                    code.Add(call.Name, result, failed);
                }

                lastFailure = failed ? FailureText(result) : null;
                await emit(new AgentEvent(AgentEventKinds.ToolResult, Tool: call.Name, Detail: Shorten(result), Ms: ms, Failed: failed)).ConfigureAwait(false);
                messages.Add(new ChatMessage(ChatRole.Tool, [new FunctionResultContent(call.CallId, result)]));
            }
        }

        return new AgentEvent(AgentEventKinds.Error, $"The model kept calling tools after the limit of {MaxToolCalls}. Try a narrower request.");
    }

    /// <summary>
    /// Runs the tool; its result as the plain text the tool wrote (our tools: JSON), and whether it reported an
    /// error. An MCP tool is called directly: through <see cref="AIFunction.InvokeAsync"/> the model would get the
    /// SDK's wrapper object with every quote escaped as ", which a small model misreads (Step 3 probe).
    /// </summary>
    private static async Task<(string Result, bool Failed)> InvokeAsync(AIFunction tool, FunctionCallContent call, CancellationToken cancellationToken)
    {
        try
        {
            if (tool is McpClientTool mcp)
            {
                var arguments = new Dictionary<string, object?>(call.Arguments ?? new Dictionary<string, object?>());
                CallToolResult result = await mcp.CallAsync(arguments, cancellationToken: cancellationToken).ConfigureAwait(false);
                string text = string.Join('\n', result.Content.OfType<TextContentBlock>().Select(c => c.Text));
                return (text, result.IsError == true);
            }

            object? value = await tool.InvokeAsync(new AIFunctionArguments(call.Arguments), cancellationToken).ConfigureAwait(false);
            string json = value is JsonElement element ? element.GetRawText() : JsonSerializer.Serialize(value);
            return (json, IsError(json));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return ($"Error: {ex.Message}", true);
        }
    }

    /// <summary>
    /// An answer that ends by offering more ("… is 42000 mm. Would you like me to select it?") is still an answer, not a
    /// clarifying question (Step 8 eval: qwen3:8b ends right answers this way).
    /// </summary>
    internal static bool EndsWithOffer(string text)
    {
        int end = text.TrimEnd().TrimEnd('?').LastIndexOfAny(['.', '!', '\n']);
        string last = end < 0 ? "" : text[(end + 1)..].Trim();
        return last.Length > 0 && System.Text.RegularExpressions.Regex.IsMatch(last,
            @"^(would you like|do you want|shall i|should i|want me to|can i help|is there anything)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    }

    /// <summary>A failed tool's message for the user: without the SDK's "An error occurred invoking 'x': " or "Error: ".</summary>
    internal static string FailureText(string result)
    {
        string text = System.Text.RegularExpressions.Regex.Replace(result.Trim(), @"^(An error occurred invoking '[^']*':\s*|Error:\s*)", "");
        if (text.StartsWith('{'))
        {
            try
            {
                using JsonDocument doc = JsonDocument.Parse(text);
                if (doc.RootElement.TryGetProperty("error", out JsonElement error) && error.ValueKind == JsonValueKind.String)
                {
                    text = error.GetString()!;
                }
            }
            catch (JsonException)
            {
            }
        }

        return text.EndsWith('.') || text.EndsWith('?') ? text : text + ".";
    }

    private static bool IsError(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("isError", out JsonElement isError)
                && isError.ValueKind == JsonValueKind.True;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>The user sees why it failed: Ollama not running, the model not installed, Revit busy.</summary>
    private static string ErrorText(Exception ex) => ex switch
    {
        HttpRequestException { StatusCode: null } => "Ollama isn't answering at localhost:11434. Start Ollama and try again.",
        _ => ex.Message,
    };

    private static string Shorten(string text) => text.Length <= DetailLength ? text : text[..DetailLength] + "…";

    /// <summary>What search_code returned during one code question: the chunks, or why it failed.</summary>
    internal sealed class CodeTurn
    {
        private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

        public List<CodeChunk> Hits { get; } = [];

        /// <summary>A code check (Step 6): the answer comes from the check reports.</summary>
        public bool IsCheck { get; init; }

        public List<CheckReport> Reports { get; } = [];

        public string? Problem { get; private set; }

        public void Add(string result, bool failed) => Add(ToolNames.SearchCode, result, failed);

        public void Add(string tool, string result, bool failed)
        {
            if (failed)
            {
                Problem = result.StartsWith("Error: ", StringComparison.Ordinal) ? result["Error: ".Length..] : result;
                return;
            }

            if (tool != ToolNames.SearchCode)
            {
                try
                {
                    if (JsonSerializer.Deserialize<CheckReport>(result, Json) is { } report)
                    {
                        Reports.Add(report);
                    }
                }
                catch (JsonException)
                {
                    Problem = "A check returned something unreadable.";
                }

                return;
            }

            try
            {
                CodeSearchResult? search = JsonSerializer.Deserialize<CodeSearchResult>(result, Json);
                foreach (CodeSearchHit hit in search?.Hits ?? [])
                {
                    if (Hits.All(h => h.Id != hit.Id))
                    {
                        Hits.Add(hit.ToChunk());
                    }
                }
            }
            catch (JsonException)
            {
                Problem = "The code search returned something unreadable.";
            }
        }
    }

    /// <summary>One conversation's user and assistant texts (tool steps stay inside their turn).</summary>
    private sealed class Conversation
    {
        public int Turns;

        public List<ChatMessage> History { get; } = [];

        public List<ChatMessage> Recent() => History.Skip(Math.Max(0, History.Count - (HistoryTurns * 2) - 1)).ToList();
    }
}
