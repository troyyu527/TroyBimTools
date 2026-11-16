using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;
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

    public Task<IReadOnlyList<DimensionTypeChoice>> ReadDimensionTypesAsync() => _requests.Enqueue(app =>
        app.ActiveUIDocument?.Document is { } doc ? DimensionTypes(doc) : (IReadOnlyList<DimensionTypeChoice>)Array.Empty<DimensionTypeChoice>());

    public Task<RunReport> RunAsync(RunRequest request) => _requests.Enqueue(app =>
    {
        var (doc, plan) = ActivePlan(app);
        return Run(doc, plan, request);
    });

    public Task<IReadOnlyList<long>> PickAsync(IReadOnlyList<long> current) => _requests.Enqueue(app =>
    {
        var (doc, plan) = ActivePlan(app);
        UIDocument ui = app.ActiveUIDocument;
        IReadOnlyList<long> picked = current.Where(id => doc.GetElement(new ElementId(id)) is not null).ToList();

        // The orange colour is a view override inside a group that is rolled back at the end: it leaves no
        // change in the model and no undo step.
        using var group = new TransactionGroup(doc, "Pick for Smart Auto-Dimension");
        group.Start();
        try
        {
            PickHighlight.Set(doc, plan, picked, true);
            ui.RefreshActiveView();
            while (true)
            {
                Reference clicked;
                try
                {
                    clicked = ui.Selection.PickObject(ObjectType.Element, new TargetSelectionFilter(),
                        $"{picked.Count} picked (orange). Click to add, click a picked one to remove. Esc when done");
                }
                catch (Autodesk.Revit.Exceptions.OperationCanceledException)
                {
                    break;
                }

                long id = clicked.ElementId.Value;
                bool adding = !picked.Contains(id);
                picked = PickRules.Toggle(picked, id);
                PickHighlight.Set(doc, plan, new[] { id }, adding);
                ui.RefreshActiveView();
            }
        }
        finally
        {
            group.RollBack();
            ui.RefreshActiveView();
        }

        return picked;
    });

    public Task<int> RemoveToolDimensionsAsync() => _requests.Enqueue(app =>
    {
        Document doc = app.ActiveUIDocument?.Document ?? throw new InvalidOperationException("Open a model first.");
        return _writer.RemoveToolDimensions(doc, app.ActiveUIDocument.ActiveView);
    });

    public Task<int> MoveToolDimensionsAsync(RunRequest request) => _requests.Enqueue(app =>
    {
        var (doc, plan) = ActivePlan(app);
        return MoveToolDimensions(doc, plan, request.OffsetPaperMm, request.Picked);
    });

    /// <summary>
    /// Live offset: plans every target at the new offset (plus the picked ones, whose column strings differ)
    /// and moves the tool's dimensions onto those lines, whatever targets are ticked now.
    /// </summary>
    public int MoveToolDimensions(Document doc, ViewPlan plan, double offsetPaperMm, IReadOnlyCollection<long>? picked = null)
    {
        if (ToolMarkStore.FindTagged(doc, plan).Count == 0)
        {
            return 0;
        }

        PlanSnapshot snapshot = _reader.ReadPlan(doc, plan);
        var options = new DimensionOptions(offsetPaperMm, snapshot.Scale);
        var strings = StringPlanner.Plan(snapshot, new DimensionTargets(), options).Strings.ToList();
        if (picked is { Count: > 0 })
        {
            strings.AddRange(StringPlanner.Plan(snapshot, new DimensionTargets(), options, picked).Strings);
        }

        return _writer.MoveToolDimensions(doc, plan, strings);
    }

    /// <summary>Read, plan and write in one API context (also used by the in-Revit checks on a view that isn't active).</summary>
    public RunReport Run(Document doc, ViewPlan plan, RunRequest request)
    {
        PlanSnapshot snapshot = _reader.ReadPlan(doc, plan);
        PlanResult planned = StringPlanner.Plan(snapshot, request.Targets, new DimensionOptions(request.OffsetPaperMm, snapshot.Scale), request.Picked);
        ElementId? type = request.DimensionTypeId is { } id ? new ElementId(id) : null;
        bool replace = request.Picked is null || request.Picked.Count == 0; // pick mode adds to what is there
        var (created, failed, replaced) = _writer.Write(doc, plan, planned.Strings, type, replace);
        return new RunReport(created, failed, planned.Skipped, replaced);
    }

    public RunReport Run(Document doc, ViewPlan plan, DimensionTargets targets, double offsetPaperMm) =>
        Run(doc, plan, new RunRequest(targets, offsetPaperMm));

    /// <summary>Linear dimension types by name, the project's default marked; Revit's unnamed internal types are left out.</summary>
    public static IReadOnlyList<DimensionTypeChoice> DimensionTypes(Document doc)
    {
        ElementId defaultId = doc.GetDefaultElementTypeId(ElementTypeGroup.LinearDimensionType);
        return new FilteredElementCollector(doc).OfClass(typeof(DimensionType)).Cast<DimensionType>()
            .Where(t => t.StyleType == DimensionStyleType.Linear && !string.IsNullOrWhiteSpace(t.Name))
            .Select(t => new DimensionTypeChoice(t.Id.Value, t.Name, t.Id == defaultId))
            .OrderBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    /// <summary>"Remove tool dimensions" in any view (the in-Revit checks use it on the test model, which isn't active).</summary>
    public int RemoveToolDimensions(Document doc, View view) => _writer.RemoveToolDimensions(doc, view);

    private static (Document Doc, ViewPlan Plan) ActivePlan(UIApplication app)
    {
        Document doc = app.ActiveUIDocument?.Document ?? throw new InvalidOperationException("Open a model first.");
        View active = app.ActiveUIDocument.ActiveView;
        return active is ViewPlan plan && ViewSummary.IsPlanType(plan.ViewType.ToString())
            ? (doc, plan)
            : throw new InvalidOperationException($"{active.Name} is not a plan. Open a floor, ceiling or structural plan.");
    }
}
