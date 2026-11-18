using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitBimAiAgent.Protocol;

namespace RevitBimAiAgent.Services;

/// <summary>Read-only questions to the open model. Runs on Revit's thread only.</summary>
public static class ModelQuery
{
    /// <summary>The active document, view, the view's level and the selection count.</summary>
    public static RevitContext ReadContext(UIApplication app)
    {
        UIDocument? uiDocument = app.ActiveUIDocument;
        if (uiDocument is null)
        {
            return new RevitContext(null, null, null, null, 0);
        }

        View view = uiDocument.Document.ActiveView;
        return new RevitContext(
            uiDocument.Document.Title,
            view?.Name,
            view?.ViewType.ToString(),
            view?.GenLevel?.Name,
            uiDocument.Selection.GetElementIds().Count);
    }
}
