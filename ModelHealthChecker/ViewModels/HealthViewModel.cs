using System.Collections.ObjectModel;
using System.Globalization;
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
    private IReadOnlyList<IssueRowViewModel> _allRows = Array.Empty<IssueRowViewModel>();

    public HealthViewModel(IRevitUiActions revit)
    {
        _revit = revit;
    }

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
        nameof(ResetIsolationCommand), nameof(ColorCommand), nameof(ClearColorsCommand))]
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
    private Task ScanAsync() => RunAsync(async () =>
    {
        ScanResult result = await _revit.ScanAsync(Scope);
        LastScan = result;
        _allRows = result.Issues.Select(i => new IssueRowViewModel(i)).ToList();
        ApplyFilter();
        NotifyActionsChanged();

        string seconds = (result.DurationMs / 1000.0).ToString("0.0", CultureInfo.InvariantCulture);
        Summary = $"Scan complete ({result.Scope}): {result.Issues.Count} issues in {result.ElementCount} elements, {seconds} s";
        return result.RuleProblems.Count == 0
            ? $"Rules: {result.RuleSetName} {result.RuleSetVersion}."
            : $"{result.RuleProblems.Count} rule problem(s): " + string.Join(" | ", result.RuleProblems.Take(3).Select(p => p.Message));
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
