using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitBimAiAgent.Services;

namespace RevitBimAiAgent.Commands;

/// <summary>Shows the BIM AI Agent pane (which starts the agent).</summary>
[Transaction(TransactionMode.ReadOnly)]
public class ShowAgentPaneCommand : IExternalCommand
{
    public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
    {
        try
        {
            commandData.Application.GetDockablePane(AgentPaneProvider.PaneId).Show();
            App.Instance?.PaneViewModel.Opened();
            return Result.Succeeded;
        }
        catch (Exception ex)
        {
            // Revit creates dockable panes only when the first model view opens; the button is disabled before that.
            App.Instance?.Log.Error("Could not show the pane", ex);
            TaskDialog.Show(App.PaneTitle, "The pane isn't available yet. Open a model, then click Agent Pane again.");
            return Result.Cancelled;
        }
    }
}
