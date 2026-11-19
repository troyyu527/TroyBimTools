using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.Extensions.AI;
using RevitBimAiAgent.Protocol;

namespace RevitBimAiAgent.AgentHost.Services;

/// <summary>The installed models and loading one; Ollama in the host, a fake in tests.</summary>
public interface IModelStore
{
    Task<string[]> InstalledAsync(CancellationToken cancellationToken);

    Task PreloadAsync(string model, CancellationToken cancellationToken);
}

/// <summary>
/// The pane's agent in the host: each turn gets Revit's context first, then the <see cref="AgentRunner"/>; the
/// model picker lists and switches the installed models, and the chosen model is loaded at once.
/// </summary>
public sealed class PaneAgent : IDisposable
{
    private readonly IRevitBridge _revit;
    private readonly IModelStore _models;
    private readonly Func<string, IChatClient> _createChat;
    private readonly HostLog? _log;
    private readonly Dictionary<string, IChatClient> _clients = new(StringComparer.Ordinal);
    private readonly object _gate = new();

    public PaneAgent(IRevitBridge revit, IReadOnlyList<AIFunction> tools, string model, Func<string, IChatClient> createChat, IModelStore models, TraceLog? trace, HostLog? log)
    {
        _revit = revit;
        _models = models;
        _createChat = createChat;
        _log = log;
        Model = model;
        Runner = new AgentRunner(Client(model), tools, trace, log);
    }

    public AgentRunner Runner { get; }

    public string Model { get; private set; }

    /// <summary>The last preload (tests wait for it).</summary>
    public Task Preloading { get; private set; } = Task.CompletedTask;

    public async IAsyncEnumerable<AgentEvent> RunAsync(ChatTurn turn, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        RevitContext context = await ContextAsync(cancellationToken).ConfigureAwait(false);
        await foreach (AgentEvent agentEvent in Runner.RunAsync(turn, context, cancellationToken).ConfigureAwait(false))
        {
            yield return agentEvent;
        }
    }

    /// <summary>The installed models; with <paramref name="select"/>, switches to that one (it must be installed) and loads it.</summary>
    public async Task<ModelList> ModelsAsync(string? select, CancellationToken cancellationToken)
    {
        string[] installed = await _models.InstalledAsync(cancellationToken).ConfigureAwait(false);
        if (select is not null && select != Model)
        {
            if (!installed.Contains(select, StringComparer.Ordinal))
            {
                throw new InvalidOperationException($"\"{select}\" isn't installed in Ollama.");
            }

            Model = select;
            Runner.Chat = Client(select);
            _log?.Info($"Model switched to {select}");
            Preload();
        }

        return new ModelList(installed, Model);
    }

    /// <summary>Loads the current model in the background; a failure (Ollama not running) is only logged: the first question reports it.</summary>
    public void Preload()
    {
        string model = Model;
        Preloading = Task.Run(async () =>
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                await _models.PreloadAsync(model, CancellationToken.None).ConfigureAwait(false);
                _log?.Info($"Model {model} loaded in {clock.ElapsedMilliseconds} ms");
            }
            catch (Exception ex)
            {
                _log?.Info($"Model {model} not preloaded: {ex.Message}");
            }
        });
    }

    public void Dispose()
    {
        lock (_gate)
        {
            foreach (IChatClient client in _clients.Values)
            {
                client.Dispose();
            }

            _clients.Clear();
        }
    }

    private IChatClient Client(string model)
    {
        lock (_gate)
        {
            if (!_clients.TryGetValue(model, out IChatClient? client))
            {
                client = _createChat(model);
                _clients[model] = client;
            }

            return client;
        }
    }

    /// <summary>What is open in Revit now; when Revit can't tell, the turn goes on without it (the tools report why).</summary>
    private async Task<RevitContext> ContextAsync(CancellationToken cancellationToken)
    {
        try
        {
            JsonElement json = await _revit.CallAsync(ToolNames.GetRevitContext, null, cancellationToken).ConfigureAwait(false);
            return json.Deserialize<RevitContext>(PipeMessage.Json) ?? new RevitContext(null, null, null, null, 0);
        }
        catch (Exception ex) when (ex is RevitUnavailableException or RevitToolException or JsonException)
        {
            _log?.Info($"No Revit context: {ex.Message}");
            return new RevitContext(null, null, null, null, 0);
        }
    }
}
