using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using TroyBimTools.Common;

namespace ModelHealthChecker.Commands;

/// <summary>Shows the About dialog. Reads nothing from the model.</summary>
[Transaction(TransactionMode.ReadOnly)]
public class AboutCommand : IExternalCommand
{
    public const string Description =
        "Checks a Revit model against rules, lists the issues with a health score, " +
        "and shows you where they are. It only checks: it never changes model data.";

    public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
    {
        AboutDialog.Show(commandData.Application, typeof(AboutCommand).Assembly, "Model Health Checker", Description);
        return Result.Succeeded;
    }
}
