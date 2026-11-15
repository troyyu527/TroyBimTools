using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using SmartAutoDimensioner.Models;
using TroyBimTools.Common;

namespace SmartAutoDimensioner.Services;

/// <summary>Revit implementation of the pane's calls, run through Common's RevitRequestHandler.</summary>
public sealed class RevitGateway : IRevitGateway
{
    private readonly RevitRequestHandler _requests;
    private readonly RevitViewReader _reader;

    public RevitGateway(RevitRequestHandler requests, RevitViewReader reader)
    {
        _requests = requests;
        _reader = reader;
    }

    public Task<ViewSummary> ReadActiveViewAsync() => _requests.Enqueue(app =>
        app.ActiveUIDocument?.Document is { } doc ? _reader.Summarize(doc, app.ActiveUIDocument.ActiveView) : ViewSummary.NoModel);
}
