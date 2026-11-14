using Autodesk.Revit.DB;
using ModelHealthChecker.Engine.Models;

namespace ModelHealthChecker.Engine.Services;

/// <summary>Reads the model's Revit warnings (doc.GetWarnings()) into WarningFacts, naming each element.</summary>
public sealed class RevitWarningReader
{
    /// <summary>
    /// All warnings; or, with <paramref name="limitTo"/>, the warnings naming an element in it, listing only
    /// those elements (a view or selection scan shows no issues outside its scope).
    /// </summary>
    public IReadOnlyList<WarningFact> Read(Document doc, ISet<long>? limitTo = null)
    {
        var facts = new List<WarningFact>();
        foreach (FailureMessage warning in doc.GetWarnings())
        {
            List<ElementId> ids = warning.GetFailingElements().Concat(warning.GetAdditionalElements())
                .Distinct()
                .Where(id => limitTo is null || limitTo.Contains(id.Value))
                .ToList();
            if (ids.Count == 0)
            {
                continue;
            }

            List<ElementRef> elements = ids
                .Select(doc.GetElement)
                .Where(e => e is not null)
                .Select(e => new ElementRef(e.Id.Value, e.UniqueId, e.Category?.Name ?? "(no category)",
                    e.Category?.BuiltInCategory.ToString()))
                .ToList();
            facts.Add(new WarningFact(warning.GetDescriptionText(), warning.GetSeverity().ToString(), elements));
        }

        return facts;
    }
}
