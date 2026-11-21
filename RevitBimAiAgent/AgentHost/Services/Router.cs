using Microsoft.Extensions.AI;
using RevitBimAiAgent.AgentHost.Models;

namespace RevitBimAiAgent.AgentHost.Services;

/// <summary>
/// The first, short call of every turn: the model classifies the request in JSON (Ollama's structured output),
/// so the loop is offered only the tools that intent needs.
/// </summary>
/// <param name="schema">Step 8's technique switch: false asks for the JSON in the prompt only, without Ollama's schema-constrained output.</param>
public sealed class Router(IChatClient chat, bool schema = true)
{
    /// <summary>The decision; <see cref="RouterDecision.Fallback"/> when the model's output isn't a decision.</summary>
    /// <param name="history">The conversation so far (user and assistant texts), the new message last.</param>
    public async Task<(RouterDecision Decision, bool Parsed)> RouteAsync(string context, IReadOnlyList<ChatMessage> history, CancellationToken cancellationToken)
    {
        List<ChatMessage> messages = [new(ChatRole.System, SystemPrompts.Router(context)), .. history];
        var options = new ChatOptions
        {
            Temperature = 0,
            ResponseFormat = schema ? ChatResponseFormat.ForJsonSchema(RouterDecision.Schema, "router_decision") : null,
        };
        ChatResponse response = await chat.GetResponseAsync(messages, options, cancellationToken).ConfigureAwait(false);
        RouterDecision? decision = RouterDecision.Parse(response.Text);
        return decision is null ? (RouterDecision.Fallback, false) : (decision, true);
    }
}
