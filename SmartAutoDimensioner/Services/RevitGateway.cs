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

    public Task<IReadOnlyList<long>> PickAsync(IReadOnlyList<long> current, DimensionTargets targets) => _requests.Enqueue(app =>
    {
        var (doc, _) = ActivePlan(app);
        var filter = new TargetSelectionFilter(targets);
        // The current picks start selected (those of a target ticked off since are dropped), so the user adds
        // to them or clicks one to deselect it; Finish / Cancel in the options bar end the pick.
        IList<Reference> preselected = current.Select(id => doc.GetElement(new ElementId(id)))
            .Where(e => e is not null && filter.AllowElement(e))
            .Select(e => new Reference(e))
            .ToList();
        try
        {
            // orange while picking, so the picks can't be mistaken for Revit's own (blue) selection
            IList<Reference> picked = PickColor.While(() => app.ActiveUIDocument.Selection.PickObjects(ObjectType.Element, filter,
                "Click the elements to dimension (click a selected one to deselect it), then Finish", preselected));
            return (IReadOnlyList<long>)picked.Select(r => r.ElementId.Value).Distinct().ToList();
        }
        catch (Autodesk.Revit.Exceptions.OperationCanceledException)
        {
            return current; // Cancel keeps the picks as they were
        }
    });

    public Task<int> RemoveToolDimensionsAsync() => _requests.Enqueue(app =>
    {
        Document doc = app.ActiveUIDocument?.Document ?? throw new InvalidOperationException("Open a model first.");
        return _writer.RemoveToolDimensions(doc, app.ActiveUIDocument.ActiveView);
    });

    public Task<int> MoveToolDimensionsAsync(RunRequest request) => _requests.Enqueue(app =>
    {
        var (doc, plan) = ActivePlan(app);
        return MoveToolDimensions(doc, plan, request);
    });

    /// <summary>
    /// Live offset: plans the request (its targets and picks, as the Run did) at the new offset and moves the
    /// tool's dimensions onto those lines; each dimension takes the string that references the same elements.
    /// </summary>
    public int MoveToolDimensions(Document doc, ViewPlan plan, RunRequest request)
    {
        if (ToolMarkStore.FindTagged(doc, plan).Count == 0)
        {
            return 0;
        }

        PlanSnapshot snapshot = _reader.ReadPlan(doc, plan);
        var options = new DimensionOptions(request.OffsetPaperMm, snapshot.Scale);
        IReadOnlyList<DimensionString> strings = StringPlanner.Plan(snapshot, request.Targets, options, request.Picked).Strings;
        return _writer.MoveToolDimensions(doc, plan, strings);
    }

    /// <summary>Read, plan and write in one API context (also used by the in-Revit checks on a view that isn't active).</summary>
    public RunReport Run(Document doc, ViewPlan plan, RunRequest request)
    {
        PlanSnapshot snapshot = _reader.ReadPlan(doc, plan);
        PlanResult planned = StringPlanner.Plan(snapshot, request.Targets, new DimensionOptions(request.OffsetPaperMm, snapshot.Scale), request.Picked);
        ElementId? type = request.DimensionTypeId is { } id ? new ElementId(id) : null;
        bool replace = request.Picked is null || request.Picked.Count == 0; // pick mode adds to what is there
        var settings = new ProjectSettings(request.Targets, ProjectSettings.InchesOf(request.OffsetPaperMm), type is null ? null : doc.GetElement(type)?.Name);
        var (created, failed, replaced) = _writer.Write(doc, plan, planned.Strings, type, replace, d => ProjectSettingsStore.Write(d, settings));
        return new RunReport(created, failed, planned.Skipped, replaced);
    }

    public Task<SavedSettings> ReadProjectSettingsAsync() => _requests.Enqueue(app =>
        app.ActiveUIDocument?.Document is { } doc
            ? new SavedSettings(ProjectKey(doc), ProjectSettingsStore.Read(doc))
            : new SavedSettings("", null));

    /// <summary>Which project is open: its path, or its title before it is first saved.</summary>
    private static string ProjectKey(Document doc) => string.IsNullOrEmpty(doc.PathName) ? doc.Title : doc.PathName;

    public RunReport Run(Document doc, ViewPlan plan, DimensionTargets targets, double offsetPaperMm) =>
        Run(doc, plan, new RunRequest(targets, offsetPaperMm));

    /// <summary>
    /// Linear dimension types by name, the project's default marked; Revit's unnamed internal types are left out,
    /// and so are arc length types, which Revit reports with the Linear style too (they measure arcs, not straight strings).
    /// </summary>
    public static IReadOnlyList<DimensionTypeChoice> DimensionTypes(Document doc)
    {
        ElementId defaultId = doc.GetDefaultElementTypeId(ElementTypeGroup.LinearDimensionType);
        return new FilteredElementCollector(doc).OfClass(typeof(DimensionType)).Cast<DimensionType>()
            .Where(t => t.StyleType == DimensionStyleType.Linear && !string.IsNullOrWhiteSpace(t.Name) && !IsArcLength(t))
            .Select(t => new DimensionTypeChoice(t.Id.Value, t.Name, t.Id == defaultId))
            .OrderBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// An arc length type. Revit 2025 gives them StyleType Linear and the family "Linear Dimension Style" (seen in
    /// S8-1), so only the name tells; the family check is kept for templates that name the family.
    /// </summary>
    public static bool IsArcLength(DimensionType type) =>
        type.FamilyName.Contains("Arc Length", StringComparison.OrdinalIgnoreCase)
        || type.Name.StartsWith("Arc Length", StringComparison.OrdinalIgnoreCase);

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
