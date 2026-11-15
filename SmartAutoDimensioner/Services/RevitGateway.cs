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
    private readonly RevitDimensionWriter _writer;

    public RevitGateway(RevitRequestHandler requests, RevitViewReader reader, RevitDimensionWriter writer)
    {
        _requests = requests;
        _reader = reader;
        _writer = writer;
    }

    public Task<ViewSummary> ReadActiveViewAsync() => _requests.Enqueue(app =>
        app.ActiveUIDocument?.Document is { } doc ? _reader.Summarize(doc, app.ActiveUIDocument.ActiveView) : ViewSummary.NoModel);

    public Task<RunReport> RunAsync(DimensionTargets targets, double offsetPaperMm) => _requests.Enqueue(app =>
    {
        Document doc = app.ActiveUIDocument?.Document ?? throw new InvalidOperationException("Open a model first.");
        View active = app.ActiveUIDocument.ActiveView;
        if (active is not ViewPlan plan || !ViewSummary.IsPlanType(plan.ViewType.ToString()))
        {
            throw new InvalidOperationException($"{active.Name} is not a plan. Open a floor, ceiling or structural plan.");
        }

        return Run(doc, plan, targets, offsetPaperMm);
    });

    /// <summary>Read, plan and write in one API context (also used by the in-Revit checks on a view that isn't active).</summary>
    public RunReport Run(Document doc, ViewPlan plan, DimensionTargets targets, double offsetPaperMm)
    {
        PlanSnapshot snapshot = _reader.ReadPlan(doc, plan);
        PlanResult planned = StringPlanner.Plan(snapshot, targets, new DimensionOptions(offsetPaperMm, snapshot.Scale));
        var (created, failed) = _writer.Write(doc, plan, planned.Strings);
        return new RunReport(created, failed, planned.Skipped);
    }
}
