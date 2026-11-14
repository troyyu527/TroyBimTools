using Autodesk.Revit.DB;
using ModelHealthChecker.Engine.Models;

namespace ModelHealthChecker.Engine.Services;

/// <summary>Collects a ModelFacts snapshot of a document and writes it as JSON (the FactDump).</summary>
public sealed class FactSnapshotService
{
    private readonly RevitElementReader _elements;
    private readonly RevitWarningReader _warnings;

    public FactSnapshotService(RevitElementReader elements, RevitWarningReader warnings)
    {
        _elements = elements;
        _warnings = warnings;
    }

    public ModelFacts Collect(Document doc)
    {
        var (elements, types) = _elements.Read(doc, RevitElementReader.DefaultCategories);
        return new ModelFacts(ModelFacts.CurrentSchemaVersion, doc.Title, doc.Application.VersionBuild,
            DateTime.UtcNow, elements, types, _warnings.Read(doc));
    }

    /// <summary>Writes the snapshot to &lt;folder&gt;/&lt;model title&gt;.json and returns the path.</summary>
    public string Write(ModelFacts facts, string folder)
    {
        Directory.CreateDirectory(folder);
        string name = string.Concat(facts.ModelTitle.Split(Path.GetInvalidFileNameChars()));
        string path = Path.Combine(folder, name + ".json");
        File.WriteAllText(path, FactsJson.Serialize(facts));
        return path;
    }
}
