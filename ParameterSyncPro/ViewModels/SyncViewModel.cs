using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ParameterSyncPro.Services;

namespace ParameterSyncPro.ViewModels;

/// <summary>
/// The Sync window's state and actions. Revit is reached only through IRevitGateway, so the window stays
/// modeless and the view model is tested with a fake.
/// </summary>
public partial class SyncViewModel : ObservableObject
{
    private readonly IRevitGateway _revit;

    public SyncViewModel(IRevitGateway revit)
    {
        _revit = revit;
    }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CountCommand))]
    private bool _isBusy;

    [ObservableProperty]
    private string _category = "OST_Doors";

    [ObservableProperty]
    private string _status = "";

    private bool CanRun() => !IsBusy;

    /// <summary>Step 1 spike: counts the category's elements through the ExternalEvent.</summary>
    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task CountAsync()
    {
        IsBusy = true;
        try
        {
            int count = await _revit.CountElementsAsync(Category);
            Status = $"{Category}: {count} element(s).";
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
