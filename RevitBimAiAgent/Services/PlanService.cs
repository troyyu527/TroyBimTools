using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitBimAiAgent.Models;
using RevitBimAiAgent.Protocol;
using TroyBimTools.Common;

namespace RevitBimAiAgent.Services;

/// <summary>What the pane does with the waiting plan.</summary>
public interface IPlanActions
{
    /// <summary>Applies the plan in Revit as one undo step.</summary>
    Task<PlanState> ApplyAsync(string planId);

    /// <summary>Drops the plan; nothing changes.</summary>
    Task<PlanState> CancelAsync(string planId);
}

/// <summary>
/// The change tools' Revit side: builds a plan from the open model (<see cref="ChangePlanBuilder"/>), draws it in the
/// view and hands it to the pane (<see cref="PlanBoard"/>); Apply and Cancel come from the pane. The model changes
/// only in <see cref="ApplyAsync"/> (N2, N7).
/// </summary>
public sealed class PlanService(RevitRequestHandler requests, PlanBoard board) : IPlanActions
{
    private readonly Dictionary<string, Document> _documents = [];

    public PlanBoard Board => board;

    public PlanPreviewServer Preview { get; } = new();

    /// <summary>Step 7: the turning circles and door clearances the checks drew (green pass, red fail); no model change.</summary>
    public PlanPreviewServer Results { get; } = new(new Guid("b2e4c7a1-3d5f-4a8e-9c1b-7f6e5d4c3b2a"), "BIM AI Agent check results",
        "Draws the results of the turning-space and door-clearance checks.", PlanPreviewServer.FailColor);

    /// <summary>Revit's thread: builds the plan, previews it and lets it wait for Apply; returns what the tool tells the model.</summary>
    public PlanProposal Propose(UIApplication app, Func<string, IPlanModel, ChangePlan> build)
    {
        UIDocument uiDocument = app.ActiveUIDocument ?? throw new InvalidOperationException("No model is open in Revit.");
        var model = new RevitPlanModel(uiDocument);
        ChangePlan plan = build(board.NextId(), model);
        Preview.Show(uiDocument, Lines(uiDocument.Document, plan, model));
        lock (_documents)
        {
            _documents[plan.Id] = uiDocument.Document;
        }

        board.Propose(plan);
        return ChangePlanBuilder.Proposal(plan);
    }

    public async Task<PlanState> ApplyAsync(string planId)
    {
        ChangePlan plan = Waiting(planId);
        PlanState state = await requests.Enqueue(app =>
        {
            Document? document = DocumentOf(planId);
            UIDocument? active = app.ActiveUIDocument;
            if (document is null || !document.IsValidObject || active is null || !active.Document.Equals(document))
            {
                return new PlanState(planId, PlanStatus.Failed, "The plan was made in another model; switch back to it, or ask again here. Nothing was changed.");
            }

            Preview.Clear(active);
            PlanState applied = ChangePlanApplier.Apply(document, plan);
            active.RefreshActiveView();
            return applied;
        }).ConfigureAwait(false);
        board.Close(state);
        return state;
    }

    public async Task<PlanState> CancelAsync(string planId)
    {
        Waiting(planId);
        await requests.Enqueue(app =>
        {
            Preview.Clear(app.ActiveUIDocument);
            return true;
        }).ConfigureAwait(false);
        var state = new PlanState(planId, PlanStatus.Cancelled, "Cancelled in the pane; nothing was changed.");
        board.Close(state);
        return state;
    }

    private ChangePlan Waiting(string planId) =>
        board.Plan(planId) is { } plan && board.State(planId).Status == PlanStatus.Waiting ? plan
        : throw new InvalidOperationException($"Plan {planId} isn't waiting any more ({board.State(planId).Status}).");

    private Document? DocumentOf(string planId)
    {
        lock (_documents)
        {
            return _documents.GetValueOrDefault(planId);
        }
    }

    /// <summary>The preview's lines: new elements from the plan, changed elements' bounding boxes (a type's elements for a type parameter).</summary>
    private static IReadOnlyList<PreviewLine> Lines(Document doc, ChangePlan plan, IPlanModel model)
    {
        var boxes = new List<(double[] Min, double[] Max)>();
        foreach (PlanItem item in plan.Items.Where(i => i.Action == PlanActions.SetParameter))
        {
            Element? element = doc.GetElement(new ElementId(item.ElementId!.Value));
            IEnumerable<Element> shown = element is ElementType type
                ? new FilteredElementCollector(doc).WhereElementIsNotElementType().Where(e => e.GetTypeId() == type.Id).Take(ChangePlan.MaxElements)
                : element is null ? [] : [element];
            foreach (Element e in shown)
            {
                if (e.get_BoundingBox(null) is { } box)
                {
                    boxes.Add((Mm(box.Min), Mm(box.Max)));
                }
            }
        }

        // Grids are in internal coordinates; a level's elevation is measured from its elevation base
        Level? anyLevel = new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>().FirstOrDefault();
        double baseMm = anyLevel is null ? 0 : ModelQuery.Mm(anyLevel.ProjectElevation - anyLevel.Elevation);
        double LevelZ(long id) => doc.GetElement(new ElementId(id)) is Level level ? ModelQuery.Mm(level.ProjectElevation) : 0;
        return PlanPreviewGeometry.Lines(plan, LevelZ, elevation => elevation + baseMm, boxes, model.Grids);
    }

    private static double[] Mm(XYZ point) => [ModelQuery.Mm(point.X), ModelQuery.Mm(point.Y), ModelQuery.Mm(point.Z)];
}
