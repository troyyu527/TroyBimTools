using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using TroyBimTools.Common;

namespace ParameterSyncPro.Commands;

/// <summary>Shows the About dialog. Reads nothing from the model.</summary>
[Transaction(TransactionMode.ReadOnly)]
public class AboutCommand : IExternalCommand
{
    public const string Title = "Parameter Sync Pro";

    public const string Description =
        "Exports chosen parameters to Excel, imports the filled-in workbook back, and shows every " +
        "difference before anything changes. Accepted changes are applied as one undoable action.";

    public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
    {
        AboutDialog.Show(commandData.Application, typeof(AboutCommand).Assembly, Title, Description);
        return Result.Succeeded;
    }
}
