using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ModelHealthChecker.Engine.Models;
using ModelHealthChecker.Engine.Services;
using ModelHealthChecker.Models;
using ModelHealthChecker.Services;

namespace ModelHealthChecker.ViewModels;

/// <summary>A scan scope as the pane's drop-down shows it.</summary>
public sealed record ScopeOption(ScopeKind Kind, string Label);

/// <summary>
/// State and actions of the Health pane: scan, the issue list with filters, and the view actions
/// (Locate, Isolate, Reset, Color, Clear colors). Isolate and Color act on the ticked rows, or on every
/// row shown when none is ticked. Revit is reached only through IRevitUiActions.
/// </summary>
public partial class HealthViewModel : ObservableObject
{
    private readonly IRevitUiActions _revit;
    private readonly IReportWriter _report;
    private readonly IHistoryStore _history;
    private IReadOnlyList<IssueRowViewModel> _allRows = Array.Empty<IssueRowViewModel>();

    public HealthViewModel(IRevitUiActions revit, IUserPrompts prompts, IReportWriter report, IHistoryStore history)
    {
        _revit = revit;
        Prompts = prompts;
        _report = report;
        _history = history;
        _revit.ElementsChanged += OnElementsChanged;
    }

    /// <summary>How long live mode waits after an edit before re-checking, so a burst of edits is checked once.</summary>
    internal TimeSpan LiveDelay { get; set; } = TimeSpan.FromMilliseconds(300);

    private LiveChangeSet _pending = LiveChangeSet.Empty;
    private bool _recheckScheduled;
    private bool _settingLiveMode;

    [ObservableProperty]
    private bool _isLiveMode;

    [ObservableProperty]
    private string _liveText = "";

    /// <summary>Turning live mode on needs a whole-model scan to update; off unregisters the updater.</summary>
    partial void OnIsLiveModeChanged(bool value)
    {
        if (_settingLiveMode)
        {
            return;
        }

        if (value && LastScan?.Scope != "model")
        {
            _settingLiveMode = true;
            IsLiveMode = false;
            _settingLiveMode = false;
            LiveText = "Live mode needs a whole-model scan first.";
            return;
        }

        _ = SetLiveModeAsync(value);
    }

    private async Task SetLiveModeAsync(bool on)
    {
        try
        {
            bool registered = await _revit.SetLiveModeAsync(on);
            LiveText = registered ? "Live: edits are checked as you work." : "";
        }
        catch (Exception ex)
        {
            _settingLiveMode = true;
            IsLiveMode = false;
            _settingLiveMode = false;
            LiveText = "Live mode failed: " + ex.Message;
        }
    }

    /// <summary>Called on Revit's thread by the updater: collect, then re-check once after a short pause.</summary>
    private void OnElementsChanged(LiveChangeSet changes)
    {
        if (!IsLiveMode || LastScan is null)
        {
            return;
        }

        _pending = _pending.Then(changes);
        if (!_recheckScheduled)
        {
            _recheckScheduled = true;
            _ = RecheckLaterAsync();
        }
    }

    /// <summary>Runs the pending re-check now (also what the delayed re-check calls).</summary>
    internal async Task RecheckPendingAsync()
    {
        LiveChangeSet changes = _pending;
        _pending = LiveChangeSet.Empty;
        _recheckScheduled = false;
        if (changes.IsEmpty || LastScan is null)
        {
            return;
        }

        try
        {
            LiveDelta delta = await _revit.RecheckAsync(changes);
            ShowScan(LiveMerge.Apply(LastScan, delta));
            int touched = delta.Rechecked.Count + delta.Deleted.Count;
            LiveText = $"Live: re-checked {touched} element(s) at {DateTime.Now:HH:mm:ss} ({delta.DurationMs} ms).";
        }
        catch (Exception ex)
        {
            LiveText = "Live re-check failed: " + ex.Message;
        }
    }

    private async Task RecheckLaterAsync()
    {
        await Task.Delay(LiveDelay);
        await RecheckPendingAsync();
    }

    /// <summary>Settable so the unattended in-Revit checks can answer the questions.</summary>
    internal IUserPrompts Prompts { get; set; }

    /// <summary>The scores of the last scans of this scope, oldest first, for the trend line.</summary>
    public ObservableCollection<double> TrendScores { get; } = new();

    [ObservableProperty]
    private string _trendText = "";

    public IReadOnlyList<ScopeOption> Scopes { get; } = new[]
    {
        new ScopeOption(ScopeKind.Model, "Whole model"),
        new ScopeOption(ScopeKind.ActiveView, "Active view"),
        new ScopeOption(ScopeKind.Selection, "Selection"),
    };

    /// <summary>The rows that pass the filters, in scan order (severity, rule, element).</summary>
    public ObservableCollection<IssueRowViewModel> Rows { get; } = new();

    [ObservableProperty]
    private ScopeKind _scope = ScopeKind.Model;

    [ObservableProperty]
    private ScanResult? _lastScan;

    [ObservableProperty]
    private string _summary = "Not scanned yet. Choose a scope and press Scan.";

    [ObservableProperty]
    private string _status = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ScanCommand), nameof(LocateCommand), nameof(IsolateCommand),
        nameof(ResetIsolationCommand), nameof(ColorCommand), nameof(ClearColorsCommand), nameof(FixCommand),
        nameof(ExportCommand))]
    private bool _isBusy;

    [ObservableProperty]
    private bool _showCritical = true;

    [ObservableProperty]
    private bool _showWarning = true;

    [ObservableProperty]
    private bool _showInfo = true;

    [ObservableProperty]
    private string _searchText = "";

    public string CountsText => LastScan is null
        ? ""
        : $"{LastScan.Counts.Critical} critical · {LastScan.Counts.Warning} warning · {LastScan.Counts.Info} info";

    public string ScoreText => LastScan is null ? "—" : LastScan.Score.ToString("0.0", CultureInfo.InvariantCulture);

    public string ShownText => LastScan is null ? "" : $"{Rows.Count} of {_allRows.Count} issues shown";

    partial void OnShowCriticalChanged(bool value) => ApplyFilter();

    partial void OnShowWarningChanged(bool value) => ApplyFilter();

    partial void OnShowInfoChanged(bool value) => ApplyFilter();

    partial void OnSearchTextChanged(string value) => ApplyFilter();

    partial void OnLastScanChanged(ScanResult? value)
    {
        OnPropertyChanged(nameof(CountsText));
        OnPropertyChanged(nameof(ScoreText));
    }

    private bool CanRun() => !IsBusy;

    private bool CanAct() => !IsBusy && LastScan is not null;

    [RelayCommand(CanExecute = nameof(CanRun))]
    private Task ScanAsync() => RunAsync(ScanAndShowAsync);

    private async Task<string> ScanAndShowAsync()
    {
        ScanResult result = await _revit.ScanAsync(Scope);
        ShowScan(result);
        UpdateHistory(result);
        if (IsLiveMode && result.Scope != "model")
        {
            IsLiveMode = false; // live updates only make sense on a whole-model result
        }

        string seconds = (result.DurationMs / 1000.0).ToString("0.0", CultureInfo.InvariantCulture);
        Summary = $"Scan complete ({result.Scope}): {result.Issues.Count} issues in {result.ElementCount} elements, {seconds} s";
        return result.RuleProblems.Count == 0
            ? $"Rules: {result.RuleSetName} {result.RuleSetVersion}."
            : $"{result.RuleProblems.Count} rule problem(s): " + string.Join(" | ", result.RuleProblems.Take(3).Select(p => p.Message));
    }

    /// <summary>Shows a scan result: rows (keeping the filters and the ticks of issues still present), counts, score.</summary>
    private void ShowScan(ScanResult result)
    {
        var ticked = Rows.Concat(_allRows).Where(r => r.IsChecked).Select(r => (r.Issue.RuleId, r.ElementId, r.Issue.Kind)).ToHashSet();
        LastScan = result;
        _allRows = result.Issues.Select(i => new IssueRowViewModel(i) { IsChecked = ticked.Contains((i.RuleId, i.ElementId, i.Kind)) }).ToList();
        ApplyFilter();
        NotifyActionsChanged();
        OnPropertyChanged(nameof(CountsText));
        OnPropertyChanged(nameof(ScoreText));
    }

    /// <summary>Adds the scan to the model's history and shows the trend of this scope (F8).</summary>
    private void UpdateHistory(ScanResult result)
    {
        try
        {
            _history.Append(result.ModelTitle, HistoryLine.From(result));
            IReadOnlyList<HistoryLine> trend = ScoreHistory.Trend(_history.Read(result.ModelTitle), result.Scope);
            TrendScores.Clear();
            foreach (HistoryLine line in trend)
            {
                TrendScores.Add(line.Score);
            }

            TrendText = ScoreHistory.Describe(trend);
        }
        catch (IOException ex)
        {
            TrendText = "History not available: " + ex.Message;
        }
    }

    /// <summary>
    /// Fix selected (F6): plans the writes for the ticked (or shown) issues, asks the user, applies them as
    /// one undo, then scans again so the list shows what is left.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanAct))]
    private Task FixAsync() => RunAsync(async () =>
    {
        IReadOnlyList<Issue> targets = Targets();
        FixPlan plan = FixPlanner.Plan(targets);
        if (plan.Writes.Count == 0)
        {
            string why = plan.Skipped.Select(s => s.Reason).Distinct().FirstOrDefault() ?? "nothing selected";
            return $"None of these {targets.Count} issue(s) can be fixed automatically ({why}).";
        }

        int onTypes = plan.Writes.Count(w => w.IsType);
        string question = $"Write {plan.Writes.Count} value(s) to fix {plan.IssueCount} issue(s)?" +
                          (onTypes > 0 ? $"\n{onTypes} of them are type parameters: every instance of those types changes." : "") +
                          (plan.Skipped.Count > 0 ? $"\n{plan.Skipped.Count} issue(s) can't be fixed and stay as they are." : "") +
                          "\nOne Undo reverts the whole fix.";
        if (!Prompts.Confirm("Fix selected issues", question))
        {
            return "Fix cancelled; nothing changed.";
        }

        FixReport report = await _revit.FixAsync(plan);
        string fixedText = $"Fixed {report.Applied.Sum(w => w.Issues.Count)} issue(s) with {report.Applied.Count} write(s)" +
                           (report.Failed.Count > 0 ? $"; {report.Failed.Count} write(s) failed: {report.Failed[0].Reason}" : "") +
                           $". Undo: \"{report.TransactionName}\".";
        await ScanAndShowAsync();
        return fixedText;
    });

    /// <summary>Export the last scan to .xlsx (F7).</summary>
    [RelayCommand(CanExecute = nameof(CanAct))]
    private Task ExportAsync() => RunAsync(() =>
    {
        ScanResult scan = LastScan!;
        string name = $"{string.Concat(scan.ModelTitle.Split(Path.GetInvalidFileNameChars()))} health {scan.StartedUtc.ToLocalTime():yyyy-MM-dd HHmm}.xlsx";
        string? path = Prompts.AskSavePath(name, "Excel workbook (*.xlsx)|*.xlsx");
        if (path is null)
        {
            return Task.FromResult("Export cancelled.");
        }

        _report.Write(scan, path);
        return Task.FromResult($"Saved {scan.Issues.Count} issue(s) to {path}.");
    });

    [RelayCommand(CanExecute = nameof(CanAct))]
    private Task LocateAsync(IssueRowViewModel? row) => RunAsync(async () =>
    {
        if (row is null)
        {
            return "Choose an issue to locate.";
        }

        long[] ids = { row.ElementId };
        LocateResult result = await _revit.LocateAsync(ids);
        if (result.Outcome == LocateOutcome.SwitchedView)
        {
            // Revit has switched views by now (the switch happens after the first request returns).
            LocateResult again = await _revit.LocateAsync(ids);
            return again.Outcome == LocateOutcome.Shown
                ? $"Opened \"{again.ViewName}\" and zoomed to element {row.ElementId}."
                : $"Opened \"{result.ViewName}\"; element {row.ElementId} is selected.";
        }

        return result.Outcome switch
        {
            LocateOutcome.Shown => $"Selected and zoomed to element {row.ElementId} in \"{result.ViewName}\".",
            LocateOutcome.NotInAnyView => $"Element {row.ElementId} is selected, but no plan or 3D view shows it (an unplaced room, for example).",
            _ => $"Element {row.ElementId} no longer exists. Scan again.",
        };
    });

    [RelayCommand(CanExecute = nameof(CanAct))]
    private Task IsolateAsync() => RunAsync(async () =>
    {
        IReadOnlyList<Issue> targets = Targets();
        if (targets.Count == 0)
        {
            return "No issues to isolate.";
        }

        List<long> ids = targets.Select(i => i.ElementId).Distinct().ToList();
        ViewActionResult result = await _revit.IsolateAsync(ids);
        return $"Isolated {ids.Count} element(s) in \"{result.ViewName}\". Reset shows everything again.";
    });

    [RelayCommand(CanExecute = nameof(CanRun))]
    private Task ResetIsolationAsync() => RunAsync(async () =>
    {
        ViewActionResult result = await _revit.ResetIsolationAsync();
        return $"Isolation reset in \"{result.ViewName}\".";
    });

    [RelayCommand(CanExecute = nameof(CanAct))]
    private Task ColorAsync() => RunAsync(async () =>
    {
        IReadOnlyList<Issue> targets = Targets();
        if (targets.Count == 0)
        {
            return "No issues to color.";
        }

        ColorResult result = await _revit.ColorAsync(IssueTargets.WorstByElement(targets));
        return result.Elements == 0
            ? $"None of these elements is visible in \"{result.ViewName}\"."
            : $"Colored {result.Elements} element(s) in \"{result.ViewName}\" by severity. Clear colors restores them.";
    });

    [RelayCommand(CanExecute = nameof(CanRun))]
    private Task ClearColorsAsync() => RunAsync(async () =>
    {
        ColorResult result = await _revit.ClearColorsAsync();
        return result.Elements == 0
            ? $"Nothing colored in \"{result.ViewName}\"."
            : $"Restored {result.Elements} element(s) in \"{result.ViewName}\".";
    });

    /// <summary>The ticked rows' issues, or every shown row's when nothing is ticked.</summary>
    internal IReadOnlyList<Issue> Targets()
    {
        List<IssueRowViewModel> ticked = Rows.Where(r => r.IsChecked).ToList();
        return (ticked.Count > 0 ? ticked : Rows.ToList()).Select(r => r.Issue).ToList();
    }

    private void ApplyFilter()
    {
        Rows.Clear();
        foreach (IssueRowViewModel row in _allRows.Where(r => SeverityShown(r.Severity) && r.Matches(SearchText)))
        {
            Rows.Add(row);
        }

        OnPropertyChanged(nameof(ShownText));
    }

    private bool SeverityShown(Severity severity) => severity switch
    {
        Severity.Critical => ShowCritical,
        Severity.Warning => ShowWarning,
        _ => ShowInfo,
    };

    private void NotifyActionsChanged()
    {
        LocateCommand.NotifyCanExecuteChanged();
        IsolateCommand.NotifyCanExecuteChanged();
        ColorCommand.NotifyCanExecuteChanged();
        FixCommand.NotifyCanExecuteChanged();
        ExportCommand.NotifyCanExecuteChanged();
    }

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
