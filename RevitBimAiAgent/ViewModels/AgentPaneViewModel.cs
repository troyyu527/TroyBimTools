using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RevitBimAiAgent.Services;

namespace RevitBimAiAgent.ViewModels;

/// <summary>The agent pane: the chat, the input box, the agent's status and Restart.</summary>
public partial class AgentPaneViewModel : ObservableObject
{
    public const string You = "You";
    public const string Agent = "Agent";

    /// <summary>Author of the lines the pane adds itself (the agent stopped).</summary>
    public const string Notice = "Notice";

    private readonly IAgentLink _agent;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
    private string _input = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
    private bool _isBusy;

    [ObservableProperty]
    private string _status = "Agent not started";

    /// <param name="agent">The agent.</param>
    /// <param name="onUi">Runs an action on the pane's thread (status events arrive on background threads).</param>
    public AgentPaneViewModel(IAgentLink agent, Action<Action> onUi)
    {
        _agent = agent;
        _agent.StatusChanged += status => onUi(() => ShowStatus(status));
    }

    public ObservableCollection<MessageViewModel> Messages { get; } = [];

    /// <summary>The pane was shown: start the agent so the first question doesn't wait for it.</summary>
    public void Opened()
    {
        if (Status == "Agent not started")
        {
            Status = "Starting the agent…";
        }

        _agent.Start();
    }

    [RelayCommand(CanExecute = nameof(CanSend))]
    private async Task SendAsync()
    {
        string text = Input.Trim();
        Input = "";
        Messages.Add(new MessageViewModel(You, text));
        IsBusy = true;
        Status = "Thinking…";
        try
        {
            string answer = await _agent.AskAsync(text, CancellationToken.None);
            Messages.Add(new MessageViewModel(Agent, answer));
            Status = "Agent ready";
        }
        catch (Exception ex)
        {
            Messages.Add(new MessageViewModel(Agent, ex.Message));
            Status = "The last request failed";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool CanSend() => !IsBusy && !string.IsNullOrWhiteSpace(Input);

    /// <summary>A stop is also written into the chat: "Agent ready" would replace it in the status line a moment later.</summary>
    private void ShowStatus(string status)
    {
        Status = status;
        if (status.StartsWith("Agent stopped", StringComparison.Ordinal))
        {
            Messages.Add(new MessageViewModel(Notice, status));
        }
    }

    [RelayCommand]
    private void Restart()
    {
        Status = "Restarting the agent…";
        _agent.Restart();
    }
}
