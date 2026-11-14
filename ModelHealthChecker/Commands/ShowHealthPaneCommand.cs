using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using ModelHealthChecker.Services;

namespace ModelHealthChecker.Commands;

/// <summary>Shows the Health Checker's dockable pane.</summary>
[Transaction(TransactionMode.ReadOnly)]
public class ShowHealthPaneCommand : IExternalCommand
{
    public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
    {
        try
        {
            commandData.Application.GetDockablePane(HealthPaneProvider.PaneId).Show();
            return Result.Succeeded;
        }
        catch (Exception ex)
        {
            // Seen 2026-11-14: on the Home screen (no model open) Revit throws "The requested
            // dockable pane has not been created yet." The button is disabled there now; this
            // catch covers any other state where the pane is missing.
            App.Instance?.Log.Error("Could not show the Health pane", ex);
            TaskDialog.Show("Model Health Checker",
                "The Health pane isn't available yet. Open a model, then click Health Pane again.");
            return Result.Cancelled;
        }
    }
}
