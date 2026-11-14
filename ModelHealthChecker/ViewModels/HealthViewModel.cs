using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ModelHealthChecker.Services;

namespace ModelHealthChecker.ViewModels;

/// <summary>
/// State and actions of the Health pane. Step 1 (spike): count walls, locate one, isolate ten, reset,
/// all through the ExternalEvent queue. The scan and issue list replace these buttons in Step 4.
/// </summary>
public partial class HealthViewModel : ObservableObject
{
    internal const string WallCategory = "OST_Walls";
    internal const int IsolateCount = 10;

    private readonly IRevitUiActions _revit;

    [ObservableProperty]
    private string _status = "Open a model, then try the buttons.";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CountWallsCommand), nameof(LocateFirstWallCommand),
        nameof(IsolateWallsCommand), nameof(ResetIsolationCommand))]
    private bool _isBusy;

    public HealthViewModel(IRevitUiActions revit)
    {
        _revit = revit;
    }

    private bool CanRun() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanRun))]
    private Task CountWallsAsync() => RunAsync(async () =>
    {
        IReadOnlyList<long> ids = await _revit.GetElementIdsAsync(WallCategory, int.MaxValue);
        return $"{ids.Count} walls in the model.";
    });

    [RelayCommand(CanExecute = nameof(CanRun))]
    private Task LocateFirstWallAsync() => RunAsync(async () =>
    {
        IReadOnlyList<long> ids = await _revit.GetElementIdsAsync(WallCategory, 1);
        if (ids.Count == 0)
        {
            return "No walls to locate.";
        }

        await _revit.LocateAsync(ids);
        return $"Selected and zoomed to wall {ids[0]}.";
    });

    [RelayCommand(CanExecute = nameof(CanRun))]
    private Task IsolateWallsAsync() => RunAsync(async () =>
    {
        IReadOnlyList<long> ids = await _revit.GetElementIdsAsync(WallCategory, IsolateCount);
        if (ids.Count == 0)
        {
            return "No walls to isolate.";
        }

        ViewActionResult result = await _revit.IsolateAsync(ids);
        return $"Isolated {ids.Count} walls in \"{result.ViewName}\"" +
               (result.NeededTransaction ? " (needed a transaction)." : ".");
    });

    [RelayCommand(CanExecute = nameof(CanRun))]
    private Task ResetIsolationAsync() => RunAsync(async () =>
    {
        ViewActionResult result = await _revit.ResetIsolationAsync();
        return $"Isolation reset in \"{result.ViewName}\".";
    });

    private async Task RunAsync(Func<Task<string>> action)
    {
        IsBusy = true;
        try
        {
            Status = await action();
        }
        catch (Exception ex)
        {
            Status = "Failed: " + ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }
}
