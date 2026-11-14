using Autodesk.Revit.DB;
using ModelHealthChecker.Engine.Models;
using ModelHealthChecker.Models;

namespace ModelHealthChecker.Services;

/// <summary>
/// Colors issue elements in a view (F11) and restores exactly the overrides they had before. The saved
/// overrides are kept per document and view for the Revit session. Call inside an API context.
/// </summary>
public sealed class ViewColorizer
{
    private readonly Dictionary<(string Document, long View), Dictionary<long, OverrideGraphicSettings>> _saved = new();

    /// <summary>Colors the elements the view shows; returns how many. One transaction, so one undo.</summary>
    public int Apply(View view, IReadOnlyDictionary<long, Severity> worstSeverity)
    {
        Document doc = view.Document;
        List<ElementId> visible = VisibleIds(view, worstSeverity.Keys);
        if (visible.Count == 0)
        {
            return 0;
        }

        ElementId solidFill = SolidFillPattern(doc);
        Dictionary<long, OverrideGraphicSettings> saved = SavedFor(view);
        using var transaction = new Transaction(doc, "Color issues");
        transaction.Start();
        foreach (ElementId id in visible)
        {
            saved.TryAdd(id.Value, view.GetElementOverrides(id)); // keep the first, i.e. the user's own
            var (r, g, b) = IssueTargets.ColorOf(worstSeverity[id.Value]);
            var color = new Color(r, g, b);
            var settings = new OverrideGraphicSettings()
                .SetProjectionLineColor(color)
                .SetCutLineColor(color)
                .SetSurfaceForegroundPatternColor(color)
                .SetCutForegroundPatternColor(color);
            if (solidFill != ElementId.InvalidElementId)
            {
                settings.SetSurfaceForegroundPatternId(solidFill).SetCutForegroundPatternId(solidFill);
            }

            view.SetElementOverrides(id, settings);
        }

        transaction.Commit();
        return visible.Count;
    }

    /// <summary>Restores the saved overrides in this view; returns how many elements.</summary>
    public int Clear(View view)
    {
        if (!_saved.Remove(Key(view), out Dictionary<long, OverrideGraphicSettings>? saved) || saved.Count == 0)
        {
            return 0;
        }

        Document doc = view.Document;
        using var transaction = new Transaction(doc, "Clear issue colors");
        transaction.Start();
        int restored = 0;
        foreach ((long id, OverrideGraphicSettings original) in saved)
        {
            var elementId = new ElementId(id);
            if (doc.GetElement(elementId) is not null)
            {
                view.SetElementOverrides(elementId, original);
                restored++;
            }
        }

        transaction.Commit();
        return restored;
    }

    private Dictionary<long, OverrideGraphicSettings> SavedFor(View view)
    {
        if (!_saved.TryGetValue(Key(view), out Dictionary<long, OverrideGraphicSettings>? saved))
        {
            saved = new Dictionary<long, OverrideGraphicSettings>();
            _saved[Key(view)] = saved;
        }

        return saved;
    }

    private static (string, long) Key(View view) => (view.Document.PathName + "|" + view.Document.Title, view.Id.Value);

    /// <summary>Of the given ids, those the view shows (other elements can't be seen colored anyway).</summary>
    internal static List<ElementId> VisibleIds(View view, IEnumerable<long> ids)
    {
        List<ElementId> wanted = ids.Select(id => new ElementId(id)).Where(id => view.Document.GetElement(id) is not null).ToList();
        if (wanted.Count == 0)
        {
            return wanted;
        }

        try
        {
            return new FilteredElementCollector(view.Document, view.Id).WherePasses(new ElementIdSetFilter(wanted)).ToElementIds().ToList();
        }
        catch (Autodesk.Revit.Exceptions.ArgumentException)
        {
            return new List<ElementId>(); // a view without model elements (schedule, sheet list, …)
        }
    }

    /// <summary>The solid fill pattern, found by its pattern (its name depends on Revit's language).</summary>
    private static ElementId SolidFillPattern(Document doc) =>
        new FilteredElementCollector(doc).OfClass(typeof(FillPatternElement)).Cast<FillPatternElement>()
            .FirstOrDefault(p => p.GetFillPattern().IsSolidFill && p.GetFillPattern().Target == FillPatternTarget.Drafting)?.Id
        ?? ElementId.InvalidElementId;
}
