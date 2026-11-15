using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using TroyBimTools.Common;

namespace SmartAutoDimensioner.Commands;

/// <summary>Shows the About dialog. Reads nothing from the model.</summary>
[Transaction(TransactionMode.ReadOnly)]
public class AboutCommand : IExternalCommand
{
    public const string Title = "Smart Auto-Dimensioner";

    public const string Description =
        "Adds dimension strings to a plan view automatically: grid to grid, structural columns to their grids, " +
        "and doors and windows along their walls. A rerun replaces only its own dimensions; one Undo removes them.";

    public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
    {
        AboutDialog.Show(commandData.Application, typeof(AboutCommand).Assembly, Title, Description);
        return Result.Succeeded;
    }
}
