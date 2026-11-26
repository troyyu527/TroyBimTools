using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SmartAutoDimensioner.Models;
using SmartAutoDimensioner.Services;

namespace SmartAutoDimensioner.ViewModels;

/// <summary>
/// The pane's state and actions: the active view and the targets visible in it with check boxes (F1, F2),
/// dimension type and offset in paper inches (F6), Pick (F11), Run (F7) and Remove tool dimensions (F8).
/// Moving the offset moves the tool's dimensions already in the view (live offset, which replaced the preview).
/// Revit is reached only through IRevitGateway, so it is tested with fakes.
/// </summary>
public partial class DimensionViewModel : ObservableObject
{
    private readonly IRevitGateway _revit;
    private readonly Action<string> _writeLog;
    private readonly TimeSpan _moveDelay;
    private CancellationTokenSource? _moveWait;
    private string? _settingsProject; // the project whose saved settings the pane has loaded
    private bool _applying;

    /// <param name="moveDelay">How long the slider must rest before the dimensions move (default 150 ms), so a drag moves them a few times, not at every tick.</param>
    public DimensionViewModel(IRevitGateway revit, Action<string>? writeLog = null, TimeSpan? moveDelay = null)
    {
        _revit = revit;
        _writeLog = writeLog ?? (_ => { });
        _moveDelay = moveDelay ?? TimeSpan.FromMilliseconds(150);
    }

    [ObservableProperty]
    private ViewSummary _view = ViewSummary.NoModel;

    [ObservableProperty]
    private string _status = "Click Refresh to read the active view.";

    [ObservableProperty]
    private bool _doGrids = true;

    [ObservableProperty]
    private bool _doColumns = true;

    [ObservableProperty]
    private bool _doDoors = true;

    [ObservableProperty]
    private bool _doWindows = true;

    [ObservableProperty]
    private bool _doWalls; // off by default: wall strings crowd a whole-plan run (user, 2026-11-25)

    [ObservableProperty]
    private bool _doFraming; // off by default: beams are close together and crowd the strings (user, 2026-11-16)

    /// <summary>The offset from the elements in paper inches (F6), 1/16" to 1" in sixteenths.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(OffsetText))]
    private double _offsetInches = PaperInches.Default;

    /// <summary>The offset as shown beside the slider: 3/8" on paper.</summary>
    public string OffsetText => PaperInches.Format(OffsetInches) + " on paper";

    public ObservableCollection<DimensionTypeChoice> DimensionTypes { get; } = new();

    /// <summary>The chosen dimension type; null = the project's default.</summary>
    [ObservableProperty]
    private DimensionTypeChoice? _dimensionType;

    /// <summary>Elements picked in pick mode (F11); empty = every visible target.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Scope))]
    [NotifyCanExecuteChangedFor(nameof(ClearPickCommand))]
    private IReadOnlyList<long> _picked = Array.Empty<long>();

    /// <summary>The last Run's result (its summary is the status line).</summary>
    [ObservableProperty]
    private RunReport _report = RunReport.Nothing;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RunCommand), nameof(PickCommand), nameof(RemoveCommand))]
    private bool _isBusy;

    public DimensionTargets Targets => new(DoGrids, DoColumns, DoDoors, DoWindows, DoWalls, DoFraming);

    public RunRequest Request => new(Targets, PaperInches.ToMm(OffsetInches), DimensionType?.Id, Picked.Count == 0 ? null : Picked);

    /// <summary>What Run will dimension: everything visible, or the picked elements.</summary>
    public string Scope => Picked.Count == 0 ? "All visible targets" : $"{Picked.Count} picked element{(Picked.Count == 1 ? "" : "s")}";

    [RelayCommand]
    private async Task RefreshAsync()
    {
        try
        {
            View = await _revit.ReadActiveViewAsync();
            Status = View.Message;
            long? chosen = DimensionType?.Id;
            DimensionTypes.Clear();
            foreach (DimensionTypeChoice t in await _revit.ReadDimensionTypesAsync())
            {
                DimensionTypes.Add(t);
            }

            DimensionType = DimensionTypes.FirstOrDefault(t => t.Id == chosen) ?? DimensionTypes.FirstOrDefault(t => t.IsDefault) ?? DimensionTypes.FirstOrDefault();

            // The project's saved settings, once per project: a later Refresh keeps what the user has changed since
            SavedSettings saved = await _revit.ReadProjectSettingsAsync();
            if (saved.Project != _settingsProject)
            {
                _settingsProject = saved.Project;
                if (saved.Settings is { } settings)
                {
                    Apply(settings);
                    Status = View.Message + " Settings saved in this project loaded.";
                }
            }
        }
        catch (Exception ex)
        {
            Status = "Could not read the view: " + ex.Message;
            _writeLog(Status);
        }
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private Task RunAsync() => Busy("Dimensioning…", async () =>
    {
        Report = await _revit.RunAsync(Request);
        Status = Report.Summary + WhySkipped(Report);
        _writeLog("Run: " + Report.Summary);
        foreach (string line in Report.Details)
        {
            _writeLog("  " + line);
        }
    }, "Could not dimension: ");

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private Task PickAsync() => Busy("Click the elements in the view (click a selected one to deselect it), then Finish.", async () =>
    {
        Picked = await _revit.PickAsync(Picked, Targets);
        Status = Picked.Count == 0 ? "Nothing picked: Run dimensions all visible targets." : $"{Scope}. Run dimensions only these.";
    }, "Could not pick: ");

    [RelayCommand(CanExecute = nameof(HasPicked))]
    private void ClearPick()
    {
        Picked = Array.Empty<long>();
        Status = "Run dimensions all visible targets.";
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private Task RemoveAsync() => Busy("Removing…", async () =>
    {
        int removed = await _revit.RemoveToolDimensionsAsync();
        Status = removed == 0 ? "No tool dimensions in this view." : $"{removed} tool dimension{(removed == 1 ? "" : "s")} removed.";
        _writeLog(Status);
    }, "Could not remove: ");

    /// <summary>When nothing was created, the commonest reason elements were left out (the full list is in the log).</summary>
    private static string WhySkipped(RunReport report) =>
        report.Created.Count == 0 && report.Skipped.Count > 0
            ? ": " + report.Skipped.GroupBy(s => s.Reason).OrderByDescending(g => g.Count()).First().Key
            : "";

    /// <summary>Sets the pane to a project's saved settings without moving any dimension (they are where those settings put them).</summary>
    private void Apply(ProjectSettings settings)
    {
        _applying = true;
        try
        {
            (DoGrids, DoColumns, DoDoors, DoWindows, DoWalls, DoFraming) = settings.Targets;
            OffsetInches = Math.Clamp(settings.OffsetInches, PaperInches.Min, PaperInches.Max);
            if (settings.DimensionTypeName is { } name && DimensionTypes.FirstOrDefault(t => t.Name == name) is { } type)
            {
                DimensionType = type;
            }
        }
        finally
        {
            _applying = false;
        }
    }

    private bool IsIdle() => !IsBusy;

    private bool HasPicked() => Picked.Count > 0;

    partial void OnOffsetInchesChanged(double value)
    {
        if (!_applying)
        {
            _ = MoveLive();
        }
    }

    /// <summary>Live offset: once the slider rests, moves the tool's dimensions in the view to the new offset.</summary>
    private async Task MoveLive()
    {
        _moveWait?.Cancel();
        var wait = _moveWait = new CancellationTokenSource();
        try
        {
            await Task.Delay(_moveDelay, wait.Token);
        }
        catch (TaskCanceledException)
        {
            return; // the slider moved again
        }

        if (IsBusy)
        {
            return;
        }

        try
        {
            int moved = await _revit.MoveToolDimensionsAsync(Request);
            if (moved > 0)
            {
                Status = $"{moved} dimension{(moved == 1 ? "" : "s")} moved to {PaperInches.Format(OffsetInches)}.";
            }
        }
        catch (Exception ex)
        {
            Status = "Could not move the dimensions: " + ex.Message;
            _writeLog(Status);
        }
    }

    private async Task Busy(string message, Func<Task> work, string failurePrefix)
    {
        IsBusy = true;
        try
        {
            Status = message;
            await work();
        }
        catch (Exception ex)
        {
            Status = failurePrefix + ex.Message;
            _writeLog(Status);
        }
        finally
        {
            IsBusy = false;
        }
    }
}
