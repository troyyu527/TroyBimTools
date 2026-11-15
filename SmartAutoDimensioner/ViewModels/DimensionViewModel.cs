using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SmartAutoDimensioner.Models;
using SmartAutoDimensioner.Services;

namespace SmartAutoDimensioner.ViewModels;

/// <summary>
/// The pane's state and actions: the active view and the targets visible in it with check boxes (F1, F2),
/// dimension type and offset (F6), Preview (F10), Pick (F11), Run with its report (F7) and Remove tool
/// dimensions (F8). Revit is reached only through IRevitGateway, so it is tested with fakes.
/// </summary>
public partial class DimensionViewModel : ObservableObject
{
    public const double MinOffset = 2, MaxOffset = 20;

    private readonly IRevitGateway _revit;
    private readonly Action<string> _writeLog;

    public DimensionViewModel(IRevitGateway revit, Action<string>? writeLog = null)
    {
        _revit = revit;
        _writeLog = writeLog ?? (_ => { });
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

    /// <summary>The offset from the elements in paper millimetres (F6), 2–20.</summary>
    [ObservableProperty]
    private double _offsetPaperMm = 10;

    public ObservableCollection<DimensionTypeChoice> DimensionTypes { get; } = new();

    /// <summary>The chosen dimension type; null = the project's default.</summary>
    [ObservableProperty]
    private DimensionTypeChoice? _dimensionType;

    /// <summary>Elements picked in pick mode (F11); empty = every visible target.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Scope))]
    [NotifyCanExecuteChangedFor(nameof(ClearPickCommand))]
    private IReadOnlyList<long> _picked = Array.Empty<long>();

    [ObservableProperty]
    private bool _isPreviewShown;

    [ObservableProperty]
    private RunReport _report = RunReport.Nothing;

    /// <summary>Refused strings and skipped elements of the last Run, one line each.</summary>
    public ObservableCollection<string> ReportLines { get; } = new();

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RunCommand), nameof(PreviewCommand), nameof(PickCommand), nameof(RemoveCommand))]
    private bool _isBusy;

    public DimensionTargets Targets => new(DoGrids, DoColumns, DoDoors, DoWindows);

    public RunRequest Request => new(Targets, OffsetPaperMm, DimensionType?.Id, Picked.Count == 0 ? null : Picked);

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
        IsPreviewShown = false;
        Report = await _revit.RunAsync(Request);
        Status = Report.Summary;
        ReportLines.Clear();
        foreach (string line in Report.Details)
        {
            ReportLines.Add(line);
        }

        _writeLog("Run: " + Report.Summary);
        foreach (FailedString f in Report.Failed)
        {
            _writeLog($"  refused: {f.Label}: {f.Reason}");
        }
    }, "Could not dimension: ");

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private Task PreviewAsync() => Busy("Drawing the preview…", async () =>
    {
        int count = await _revit.PreviewAsync(Request);
        IsPreviewShown = count > 0;
        Status = count == 0 ? "Nothing to dimension with these settings." : $"Preview: {count} strings. Run creates them; Hide removes the drawing.";
    }, "Could not draw the preview: ");

    [RelayCommand]
    private async Task ClearPreviewAsync()
    {
        await _revit.ClearPreviewAsync();
        IsPreviewShown = false;
        Status = "Preview hidden.";
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task PickAsync()
    {
        await Busy("Pick in the view, then click Finish (Esc cancels)…", async () =>
        {
            IReadOnlyList<long> picked = await _revit.PickAsync();
            if (picked.Count > 0)
            {
                Picked = picked;
            }

            Status = picked.Count == 0 ? "Nothing picked." : $"{Scope}. Run dimensions only these.";
        }, "Could not pick: ");
        await RedrawPreview();
    }

    [RelayCommand(CanExecute = nameof(HasPicked))]
    private async Task ClearPickAsync()
    {
        Picked = Array.Empty<long>();
        Status = "Run dimensions all visible targets.";
        await RedrawPreview();
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private Task RemoveAsync() => Busy("Removing…", async () =>
    {
        int removed = await _revit.RemoveToolDimensionsAsync();
        Status = removed == 0 ? "No tool dimensions in this view." : $"{removed} tool dimension{(removed == 1 ? "" : "s")} removed.";
        _writeLog(Status);
    }, "Could not remove: ");

    private bool IsIdle() => !IsBusy;

    private bool HasPicked() => Picked.Count > 0;

    // The preview follows the settings while it is shown (F10).
    partial void OnOffsetPaperMmChanged(double value) => _ = RedrawPreview();

    partial void OnDoGridsChanged(bool value) => _ = RedrawPreview();

    partial void OnDoColumnsChanged(bool value) => _ = RedrawPreview();

    partial void OnDoDoorsChanged(bool value) => _ = RedrawPreview();

    partial void OnDoWindowsChanged(bool value) => _ = RedrawPreview();

    private async Task RedrawPreview()
    {
        if (!IsPreviewShown || IsBusy)
        {
            return;
        }

        try
        {
            int count = await _revit.PreviewAsync(Request);
            IsPreviewShown = count > 0;
            Status = $"Preview: {count} strings.";
        }
        catch (Exception ex)
        {
            Status = "Could not draw the preview: " + ex.Message;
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
