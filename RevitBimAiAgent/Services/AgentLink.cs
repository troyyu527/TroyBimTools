using RevitBimAiAgent.Protocol;

namespace RevitBimAiAgent.Services;

/// <summary>The real agent: the host process (<see cref="HostLauncher"/>) reached over the pipe (<see cref="AgentPipeServer"/>).</summary>
public sealed class AgentLink : IAgentLink
{
    /// <summary>How long a question waits for a just-started host to connect.</summary>
    public static readonly TimeSpan HostStartTimeout = TimeSpan.FromSeconds(20);

    private readonly AgentPipeServer _pipe;
    private readonly HostLauncher _launcher;

    public AgentLink(AgentPipeServer pipe, HostLauncher launcher)
    {
        _pipe = pipe;
        _launcher = launcher;
        _launcher.StatusChanged += status => StatusChanged?.Invoke(status);
        _pipe.PaneConnectionChanged += connected => { if (connected) StatusChanged?.Invoke("Agent ready"); };
    }

    public event Action<string>? StatusChanged;

    public void Start() => _launcher.EnsureStarted();

    public void Restart() => _launcher.Restart();

    public Task<AgentEvent> AskAsync(ChatTurn turn, Action<AgentEvent> onStep, CancellationToken cancellationToken)
    {
        _launcher.EnsureStarted();
        return _pipe.AskAsync(turn, onStep, HostStartTimeout, cancellationToken);
    }

    public Task<ModelList> ModelsAsync(string? select, CancellationToken cancellationToken)
    {
        _launcher.EnsureStarted();
        return _pipe.ModelsAsync(select, HostStartTimeout, cancellationToken);
    }
}
