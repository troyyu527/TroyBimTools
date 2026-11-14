using Autodesk.Revit.DB;
using ModelHealthChecker.Engine.Models;

namespace ModelHealthChecker.Engine.Services;

/// <summary>Reads the model's Revit warnings (doc.GetWarnings()) into WarningFacts.</summary>
public sealed class RevitWarningReader
{
    public IReadOnlyList<WarningFact> Read(Document doc) =>
        doc.GetWarnings()
            .Select(w => new WarningFact(
                w.GetDescriptionText(),
                w.GetSeverity().ToString(),
                w.GetFailingElements().Concat(w.GetAdditionalElements()).Select(id => id.Value).ToList()))
            .ToList();
}
