using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using TroyBimTools.Common;

namespace AutoSheetGenerator.Commands;

/// <summary>Shows the About dialog. Reads nothing from the model.</summary>
[Transaction(TransactionMode.ReadOnly)]
public class AboutCommand : IExternalCommand
{
    public const string Title = "Auto-Sheet Generator";

    public const string Description =
        "Creates sheets from a sheet list (Excel or CSV) with their title blocks, parameters and views, " +
        "after a preview of every row, as one undoable action; then exports them to PDF and DWG.";

    public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
    {
        AboutDialog.Show(commandData.Application, typeof(AboutCommand).Assembly, Title, Description);
        return Result.Succeeded;
    }
}
