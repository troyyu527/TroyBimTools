namespace RevitBimAiAgent.Services;

/// <summary>The pane's view of the agent: start it, ask it, restart it, hear what happened. Faked in tests and the UI preview.</summary>
public interface IAgentLink
{
    /// <summary>A short status for the pane ("Agent ready", "Agent stopped — restarted"); raised on a background thread.</summary>
    event Action<string>? StatusChanged;

    /// <summary>Starts the agent unless it is running.</summary>
    void Start();

    /// <summary>The user's Restart after the agent stopped.</summary>
    void Restart();

    /// <summary>The agent's answer to the user's text; the exception's message is for the user.</summary>
    Task<string> AskAsync(string text, CancellationToken cancellationToken);
}
