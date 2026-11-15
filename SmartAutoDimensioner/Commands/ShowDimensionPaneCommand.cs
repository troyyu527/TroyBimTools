using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using SmartAutoDimensioner.Services;

namespace SmartAutoDimensioner.Commands;

/// <summary>Shows the Smart Auto-Dimensioner's dockable pane and reads the active view into it.</summary>
[Transaction(TransactionMode.ReadOnly)]
public class ShowDimensionPaneCommand : IExternalCommand
{
    public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
    {
        try
        {
            commandData.Application.GetDockablePane(DimensionPaneProvider.PaneId).Show();
            App.Instance?.PaneViewModel.RefreshCommand.Execute(null);
            return Result.Succeeded;
        }
        catch (Exception ex)
        {
            // Revit throws "The requested dockable pane has not been created yet." when no model view has
            // opened; the button is disabled then, so this covers any other state where the pane is missing.
            App.Instance?.Log.Error("Could not show the pane", ex);
            TaskDialog.Show(App.PaneTitle, "The pane isn't available yet. Open a model, then click Dimension Pane again.");
            return Result.Cancelled;
        }
    }
}
