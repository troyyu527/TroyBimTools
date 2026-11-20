using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RevitBimAiAgent.Protocol;
using RevitBimAiAgent.Services;

namespace RevitBimAiAgent.ViewModels;

/// <summary>
/// The preview card of the plan waiting for the user (F4): what it changes or creates, warnings, and Apply / Cancel.
/// Nothing in the model changes before Apply.
/// </summary>
public partial class ChangePlanViewModel(ChangePlan plan, IPlanActions actions) : ObservableObject
{
    /// <summary>Lines the card lists before "… and N more".</summary>
    public const int ShownItems = 30;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ApplyCommand), nameof(CancelCommand))]
    private bool _isWorking;

    [ObservableProperty]
    private string? _problem;

    public string Id => plan.Id;

    public string Title => plan.Title;

    /// <summary>"4 new elements", "Changes 16 elements".</summary>
    public string Summary =>
        plan.Items.All(i => i.Action == PlanActions.SetParameter) ? $"Changes {plan.Affected} element{(plan.Affected == 1 ? "" : "s")}"
        : $"{plan.Affected} new element{(plan.Affected == 1 ? "" : "s")}";

    public IReadOnlyList<string> Items { get; } =
        [.. plan.Items.Take(ShownItems).Select(i => i.Label), .. plan.Items.Count > ShownItems ? [$"… and {plan.Items.Count - ShownItems} more"] : Array.Empty<string>()];

    public IReadOnlyList<string> Warnings => plan.Warnings;

    public bool HasWarnings => plan.Warnings.Count > 0;

    [RelayCommand(CanExecute = nameof(CanAct))]
    private Task ApplyAsync() => Run(() => actions.ApplyAsync(plan.Id));

    [RelayCommand(CanExecute = nameof(CanAct))]
    private Task CancelAsync() => Run(() => actions.CancelAsync(plan.Id));

    private bool CanAct() => !IsWorking;

    /// <summary>The outcome reaches the pane through the board; only a failure to run is shown on the card.</summary>
    private async Task Run(Func<Task<PlanState>> action)
    {
        IsWorking = true;
        Problem = null;
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            Problem = ex.Message;
        }
        finally
        {
            IsWorking = false;
        }
    }
}
