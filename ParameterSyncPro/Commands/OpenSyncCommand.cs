using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace ParameterSyncPro.Commands;

/// <summary>Opens the modeless Sync window (or brings it to the front if it is already open).</summary>
[Transaction(TransactionMode.ReadOnly)]
public class OpenSyncCommand : IExternalCommand
{
    public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
    {
        App app = App.Instance ?? throw new InvalidOperationException("Parameter Sync Pro did not start; see its log.");
        app.ShowSyncWindow(commandData.Application.MainWindowHandle);
        return Result.Succeeded;
    }
}
