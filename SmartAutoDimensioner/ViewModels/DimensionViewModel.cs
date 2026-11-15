using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SmartAutoDimensioner.Models;
using SmartAutoDimensioner.Services;

namespace SmartAutoDimensioner.ViewModels;

/// <summary>
/// The pane's state and actions. Step 1: reads the active view through the gateway and shows its kind and
/// the visible targets with counts (F1, F2). Revit is reached only through IRevitGateway, so it is tested with fakes.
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
