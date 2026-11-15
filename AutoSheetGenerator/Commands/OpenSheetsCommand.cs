using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace AutoSheetGenerator.Commands;

/// <summary>Opens the modeless Auto-Sheet Generator window (or brings it to the front if it is open).</summary>
[Transaction(TransactionMode.ReadOnly)]
public class OpenSheetsCommand : IExternalCommand
{
    public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
    {
        App app = App.Instance ?? throw new InvalidOperationException("Auto-Sheet Generator did not start; see its log.");
        app.ShowSheetWindow(commandData.Application.MainWindowHandle);
        return Result.Succeeded;
    }
}
