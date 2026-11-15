using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SmartAutoDimensioner.Models;
using SmartAutoDimensioner.Services;

namespace SmartAutoDimensioner.ViewModels;

/// <summary>
/// The pane's state and actions: reads the active view and shows its kind and the visible targets with counts
/// (F1, F2); Run plans and creates the strings and shows the report (F7). Revit is reached only through
/// IRevitGateway, so it is tested with fakes.
/// </summary>
public partial class DimensionViewModel : ObservableObject
{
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

    /// <summary>The targets Run dimensions. Steps 3–4: grids and columns; doors and windows follow in Step 5.</summary>
    public DimensionTargets Targets { get; set; } = new(Grids: true, Columns: true, Doors: false, Windows: false);

    /// <summary>The offset from the elements in paper millimetres (F6).</summary>
    [ObservableProperty]
    private double _offsetPaperMm = 10;

    [ObservableProperty]
    private RunReport _report = RunReport.Nothing;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RunCommand))]
    private bool _isRunning;

    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task RunAsync()
    {
        IsRunning = true;
        try
        {
            Status = "Dimensioning…";
            Report = await _revit.RunAsync(Targets, OffsetPaperMm);
            Status = Report.Summary;
            _writeLog("Run: " + Report.Summary);
            foreach (FailedString f in Report.Failed)
            {
                _writeLog($"  refused: {f.Label}: {f.Reason}");
            }
        }
        catch (Exception ex)
        {
            Status = "Could not dimension: " + ex.Message;
            _writeLog(Status);
        }
        finally
        {
            IsRunning = false;
        }
    }

    private bool CanRun() => !IsRunning;

    [RelayCommand]
    private async Task RefreshAsync()
    {
        try
        {
            View = await _revit.ReadActiveViewAsync();
            Status = View.Message;
        }
        catch (Exception ex)
        {
            Status = "Could not read the view: " + ex.Message;
            _writeLog(Status);
        }
    }
}
