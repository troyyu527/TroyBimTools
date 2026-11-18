using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using TroyBimTools.Common;

namespace RevitBimAiAgent.Commands;

/// <summary>Shows the About dialog. Reads nothing from the model.</summary>
[Transaction(TransactionMode.ReadOnly)]
public class AboutCommand : IExternalCommand
{
    public const string Title = "Revit BIM AI Agent";

    public const string Description =
        "An AI assistant for Revit that runs entirely on this computer: a local model chooses the actions, " +
        "every change is previewed and applied only when you click Apply, as one undo step, and code " +
        "questions are answered from your own index of the building codes, with citations.";

    public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
    {
        AboutDialog.Show(commandData.Application, typeof(AboutCommand).Assembly, Title, Description);
        return Result.Succeeded;
    }
}
