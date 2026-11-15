using Autodesk.Revit.DB;
using Autodesk.Revit.DB.ExtensibleStorage;

namespace SmartAutoDimensioner.Services;

/// <summary>
/// The tool's tag on every dimension it creates (F8): an Extensible Storage entity, so a rerun replaces only
/// the tool's own dimensions and "Remove tool dimensions" never touches the user's. Saved with the model.
/// </summary>
public static class ToolMarkStore
{
    /// <summary>Fixed for good: changing it would orphan the tags in models already dimensioned.</summary>
    public static readonly Guid SchemaId = new("6B0E3C52-5D8F-4A51-9C27-3E4B1F7A9D10");

    private const string Field = "CreatedBy";

    /// <summary>The schema, created on first use (needs no transaction).</summary>
    public static Schema GetSchema() => Schema.Lookup(SchemaId) ?? Build();

    /// <summary>Tags a dimension the tool created (inside the caller's transaction).</summary>
    public static void Tag(Element element)
    {
        Schema schema = GetSchema();
        var entity = new Entity(schema);
        entity.Set(Field, $"{App.ProjectName} {typeof(ToolMarkStore).Assembly.GetName().Version}");
        element.SetEntity(entity);
    }

    public static bool IsTagged(Element element) =>
        Schema.Lookup(SchemaId) is { } schema && element.GetEntity(schema).IsValid();

    /// <summary>The tool's dimensions in this view (owned by it), never anything else.</summary>
    public static IReadOnlyList<ElementId> FindTagged(Document doc, View view) =>
        Schema.Lookup(SchemaId) is null
            ? Array.Empty<ElementId>()
            : new FilteredElementCollector(doc, view.Id).OfClass(typeof(Dimension)).WherePasses(new ExtensibleStorageFilter(SchemaId))
                .Where(e => e.OwnerViewId == view.Id).Select(e => e.Id).ToList();

    private static Schema Build()
    {
        var builder = new SchemaBuilder(SchemaId);
        builder.SetSchemaName("TroyBimToolsSmartAutoDimension");
        builder.SetDocumentation("Marks dimensions created by the Smart Auto-Dimensioner add-in.");
        builder.SetReadAccessLevel(AccessLevel.Public);
        builder.SetWriteAccessLevel(AccessLevel.Public);
        builder.AddSimpleField(Field, typeof(string));
        return builder.Finish();
    }
}
