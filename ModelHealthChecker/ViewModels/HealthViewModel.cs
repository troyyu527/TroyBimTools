using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ModelHealthChecker.Engine.Models;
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

    /// <summary>
    /// Live mode works on a whole-model scan (changed elements are re-checked and merged) and on an
    /// active-view scan (the scanned view is scanned again). Not on a selection scan: the selection changes
    /// with every click, so it is a one-off check.
    /// </summary>
    internal static bool LiveWorksOn(ScanResult? scan) => scan is not null && (IsModelScope(scan) || IsViewScope(scan));

    private static bool IsModelScope(ScanResult scan) => scan.Scope == "model";

    private static bool IsViewScope(ScanResult scan) => scan.Scope.StartsWith("view:", StringComparison.Ordinal);

    /// <summary>Turning live mode on needs a whole-model or active-view scan; off unregisters the updater.</summary>
    partial void OnIsLiveModeChanged(bool value)
    {
        if (_settingLiveMode)
        {
            return;
        }

        if (value && !LiveWorksOn(LastScan))
        {
            _settingLiveMode = true;
            IsLiveMode = false;
            _settingLiveMode = false;
            LiveText = "Live mode needs a whole-model or active-view scan first.";
            return;
        }

        if (!value)
        {
            LiveText = ""; // now, not after Revit answers, so a reason set right after this stays shown
        }

        _ = SetLiveModeAsync(value);
    }

    private async Task SetLiveModeAsync(bool on)
    {
        try
        {
            bool registered = await _revit.SetLiveModeAsync(on);
            if (on && registered)
            {
                LiveText = "Live: edits are checked as you work.";
            }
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
            if (IsViewScope(LastScan))
            {
                ScanResult view = await _revit.RescanLastViewAsync();
                ShowScan(view);
                LiveText = $"Live: re-checked {view.Scope} at {DateTime.Now:HH:mm:ss} ({view.DurationMs} ms).";
                return;
            }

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
        nameof(ResetIsolationCommand), nameof(ColorCommand), nameof(ClearColorsCommand), nameof(ExportCommand))]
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
        if (IsLiveMode && !LiveWorksOn(result))
        {
            IsLiveMode = false;
            LiveText = "Live is off: it works on whole-model and active-view scans.";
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
