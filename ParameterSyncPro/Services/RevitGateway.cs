using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using TroyBimTools.Common;

namespace ParameterSyncPro.Services;

/// <summary>Revit implementation of the window's calls, run through Common's RevitRequestHandler.</summary>
public sealed class RevitGateway : IRevitGateway
{
    private readonly RevitRequestHandler _requests;

    public RevitGateway(RevitRequestHandler requests)
    {
        _requests = requests;
    }

    public Task<int> CountElementsAsync(string builtInCategory) =>
        _requests.Enqueue(app =>
        {
            var category = Enum.Parse<BuiltInCategory>(builtInCategory);
            return new FilteredElementCollector(ActiveDocument(app)).OfCategory(category).WhereElementIsNotElementType().GetElementCount();
        });

    private static Document ActiveDocument(UIApplication app) =>
        app.ActiveUIDocument?.Document ?? throw new InvalidOperationException("Open a model first.");
}
