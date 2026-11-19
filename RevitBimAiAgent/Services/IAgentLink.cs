using RevitBimAiAgent.Protocol;

namespace RevitBimAiAgent.Services;

/// <summary>The pane's view of the agent: start it, ask it, stop it, pick its model, hear what happened. Faked in tests and the UI preview.</summary>
public interface IAgentLink
{
    /// <summary>A short status for the pane ("Agent ready", "Agent stopped — restarted"); raised on a background thread.</summary>
    event Action<string>? StatusChanged;

    /// <summary>Starts the agent unless it is running.</summary>
    void Start();

    /// <summary>The user's Restart after the agent stopped.</summary>
    void Restart();

    /// <summary>
    /// The agent's final answer or question to the turn; <paramref name="onStep"/> gets its steps as they happen (on
    /// a background thread). Cancelling stops the turn. The exception's message is for the user.
    /// </summary>
    Task<AgentEvent> AskAsync(ChatTurn turn, Action<AgentEvent> onStep, CancellationToken cancellationToken);

    /// <summary>The installed models and the current one; with <paramref name="select"/>, switches to it.</summary>
    Task<ModelList> ModelsAsync(string? select, CancellationToken cancellationToken);
}
