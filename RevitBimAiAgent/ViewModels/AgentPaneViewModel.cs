using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RevitBimAiAgent.Protocol;
using RevitBimAiAgent.Services;

namespace RevitBimAiAgent.ViewModels;

/// <summary>
/// The agent pane: the chat (answers appear as the model writes them), Send and Stop, New chat, the model picker,
/// the trace of the agent's steps, the agent's status and Restart.
/// </summary>
public partial class AgentPaneViewModel : ObservableObject
{
    public const string You = "You";
    public const string Agent = "Agent";

    /// <summary>Author of the lines the pane adds itself (the agent stopped, Stop clicked).</summary>
    public const string Notice = "Notice";

    public const string Ready = "Agent ready";

    private readonly IAgentLink _agent;
    private readonly Action<Action> _onUi;
    private CancellationTokenSource? _running;
    private bool _showingModels;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
    private string _input = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SendCommand), nameof(StopCommand), nameof(NewChatCommand))]
    private bool _isBusy;

    [ObservableProperty]
    private string _status = "Agent not started";

    [ObservableProperty]
    private string? _selectedModel;

    /// <param name="agent">The agent.</param>
    /// <param name="onUi">Runs an action on the pane's thread (status events and the agent's steps arrive on background threads).</param>
    public AgentPaneViewModel(IAgentLink agent, Action<Action> onUi)
    {
        _agent = agent;
        _onUi = onUi;
        _agent.StatusChanged += status => onUi(() => ShowStatus(status));
    }

    public ObservableCollection<MessageViewModel> Messages { get; } = [];

    /// <summary>The steps of the current conversation: routes, tool calls and results.</summary>
    public ObservableCollection<TraceItemViewModel> Trace { get; } = [];

    /// <summary>The models installed in Ollama.</summary>
    public ObservableCollection<string> Models { get; } = [];

    /// <summary>Turns with this id share the conversation; New chat starts another.</summary>
    public string ConversationId { get; private set; } = NewId();

    /// <summary>The pane was shown: start the agent so the first question doesn't wait for it.</summary>
    public void Opened()
    {
        if (Status == "Agent not started")
        {
            Status = "Starting the agent…";
        }

        _agent.Start();
        if (Status == Ready && Models.Count == 0)
        {
            _ = LoadModelsAsync(null);
        }
    }

    [RelayCommand(CanExecute = nameof(CanSend))]
    private async Task SendAsync()
    {
        string text = Input.Trim();
        Input = "";
        Messages.Add(new MessageViewModel(You, text));
        IsBusy = true;
        Status = "Thinking…";
        using var running = new CancellationTokenSource();
        _running = running;
        MessageViewModel? answer = null;
        try
        {
            AgentEvent final = await _agent.AskAsync(new ChatTurn(ConversationId, text), step => _onUi(() => Show(step, ref answer)), running.Token);
            answer ??= Add(new MessageViewModel(Agent, ""));
            answer.Text = final.Text ?? "";
            answer.IsQuestion = final.Kind == AgentEventKinds.Question;
            Status = Ready;
        }
        catch (Exception ex) when (running.IsCancellationRequested || ex.Message == "Stopped.")
        {
            Messages.Add(new MessageViewModel(Notice, "Stopped."));
            Status = Ready;
        }
        catch (Exception ex)
        {
            Messages.Add(new MessageViewModel(Agent, ex.Message));
            Status = "The last request failed";
        }
        finally
        {
            _running = null;
            IsBusy = false;
        }
    }

    private bool CanSend() => !IsBusy && !string.IsNullOrWhiteSpace(Input);

    /// <summary>Stops the answer being written; the conversation stays.</summary>
    [RelayCommand(CanExecute = nameof(IsBusy))]
    private void Stop()
    {
        Status = "Stopping…";
        _running?.Cancel();
    }

    [RelayCommand(CanExecute = nameof(CanStartNewChat))]
    private void NewChat()
    {
        Messages.Clear();
        Trace.Clear();
        ConversationId = NewId();
    }

    private bool CanStartNewChat() => !IsBusy;

    [RelayCommand]
    private void Restart()
    {
        Status = "Restarting the agent…";
        _agent.Restart();
    }

    /// <summary>The user picked another model: the agent switches (and loads it) before the next question.</summary>
    partial void OnSelectedModelChanged(string? value)
    {
        if (!_showingModels && value is not null)
        {
            _ = LoadModelsAsync(value);
        }
    }

    private async Task LoadModelsAsync(string? select)
    {
        try
        {
            ModelList models = await _agent.ModelsAsync(select, CancellationToken.None);
            _onUi(() => ShowModels(models));
        }
        catch (Exception ex)
        {
            _onUi(() => Messages.Add(new MessageViewModel(Notice, $"Models: {ex.Message}")));
        }
    }

    private void ShowModels(ModelList models)
    {
        _showingModels = true;
        try
        {
            Models.Clear();
            foreach (string model in models.Installed.Contains(models.Current) ? models.Installed : [models.Current, .. models.Installed])
            {
                Models.Add(model);
            }

            SelectedModel = models.Current;
        }
        finally
        {
            _showingModels = false;
        }
    }

    /// <summary>One step of the agent: streamed text grows the answer; routes and tool calls go to the trace.</summary>
    private void Show(AgentEvent step, ref MessageViewModel? answer)
    {
        switch (step.Kind)
        {
            case AgentEventKinds.Delta:
                answer ??= Add(new MessageViewModel(Agent, ""));
                answer.Text += step.Text;
                break;
            case AgentEventKinds.Route:
                Trace.Add(new TraceItemViewModel($"Route: {step.Text}{Duration(step)}", step.Tools is { Length: > 0 } tools ? "Tools: " + string.Join(", ", tools) : "No tools"));
                break;
            case AgentEventKinds.ToolCall:
                Status = $"Calling {step.Tool}…";
                // Text written before a tool call was the model thinking aloud; the answer comes after the results
                if (answer is not null)
                {
                    Messages.Remove(answer);
                    answer = null;
                }

                Trace.Add(new TraceItemViewModel($"→ {step.Tool}", step.Detail));
                break;
            case AgentEventKinds.ToolResult:
                Status = "Thinking…";
                Trace.Add(new TraceItemViewModel($"← {step.Tool}{Duration(step)}{(step.Failed == true ? " (failed)" : "")}", step.Detail, step.Failed == true));
                break;
        }
    }

    private MessageViewModel Add(MessageViewModel message)
    {
        Messages.Add(message);
        return message;
    }

    /// <summary>A stop is also written into the chat: "Agent ready" would replace it in the status line a moment later.</summary>
    private void ShowStatus(string status)
    {
        Status = status;
        if (status.StartsWith("Agent stopped", StringComparison.Ordinal))
        {
            Messages.Add(new MessageViewModel(Notice, status));
        }
        else if (status == Ready && Models.Count == 0)
        {
            _ = LoadModelsAsync(null);
        }
    }

    private static string Duration(AgentEvent step) => step.Ms is { } ms and > 0 ? $": {ms} ms" : "";

    private static string NewId() => Guid.NewGuid().ToString("N");
}
