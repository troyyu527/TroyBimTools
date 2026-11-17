using Autodesk.Revit.DB;
using Autodesk.Revit.DB.ExtensibleStorage;
using SmartAutoDimensioner.Models;

namespace SmartAutoDimensioner.Services;

/// <summary>
/// The pane's settings for a whole project, in Extensible Storage on one DataStorage element: an element that
/// exists only to hold add-in data, invisible to users and saved with the .rvt, so the settings travel with the
/// project to everyone who opens it.
///
/// Compared with ToolMarkStore (a tag on each dimension, data about an element), this is data about the project,
/// so it lives on its own element rather than on ProjectInformation (which other tools and users edit, and
/// which a worksharing user must own to write to).
///
/// Users can read it (Public) but only Troy BIM Tools add-ins can write it (Vendor: Revit checks the VendorId in
/// the calling add-in's .addin manifest). A schema can never change once a model holds it, so a new field means a
/// new schema GUID (v2) and a Read that falls back to v1 and converts it; the version field is there for that.
/// </summary>
public static class ProjectSettingsStore
{
    /// <summary>Schema v1. Fixed for good: projects saved with it keep their settings only while this is read.</summary>
    public static readonly Guid SchemaId = new("A3C7E915-2B64-4F0D-8E1A-5D9B7C3F6E28");

    private const string Vendor = "TroyBimTools";
    private const int Version = 1;

    private static readonly string[] TargetFields = { "Grids", "Columns", "Doors", "Windows", "Walls", "Framing" };

    /// <summary>The settings saved in the project, or null when it has none (or a newer add-in saved a schema this one can't read).</summary>
    public static ProjectSettings? Read(Document doc)
    {
        if (Schema.Lookup(SchemaId) is not { } schema || Holder(doc) is not { } holder)
        {
            return null;
        }

        Entity entity = holder.GetEntity(schema);
        if (!entity.IsValid())
        {
            return null;
        }

        bool[] t = TargetFields.Select(f => entity.Get<bool>(f)).ToArray();
        string type = entity.Get<string>("DimensionType");
        return new ProjectSettings(new DimensionTargets(t[0], t[1], t[2], t[3], t[4], t[5]),
            entity.Get<double>("OffsetInches", UnitTypeId.General), string.IsNullOrEmpty(type) ? null : type);
    }

    /// <summary>Saves the settings, creating the DataStorage element the first time. Call it inside a transaction.</summary>
    public static void Write(Document doc, ProjectSettings settings)
    {
        Schema schema = GetSchema();
        var entity = new Entity(schema);
        entity.Set("Version", Version);
        bool[] t = { settings.Targets.Grids, settings.Targets.Columns, settings.Targets.Doors, settings.Targets.Windows, settings.Targets.Walls, settings.Targets.Framing };
        for (int i = 0; i < TargetFields.Length; i++)
        {
            entity.Set(TargetFields[i], t[i]);
        }

        entity.Set("OffsetInches", settings.OffsetInches, UnitTypeId.General);
        entity.Set("DimensionType", settings.DimensionTypeName ?? "");
        entity.Set("SavedBy", $"{App.ProjectName} {typeof(ProjectSettingsStore).Assembly.GetName().Version}");

        DataStorage holder = Holder(doc) ?? DataStorage.Create(doc);
        holder.SetEntity(entity);
    }

    /// <summary>The project's one DataStorage element with these settings, found by its schema (a quick filter).</summary>
    public static DataStorage? Holder(Document doc) =>
        Schema.Lookup(SchemaId) is null
            ? null
            : new FilteredElementCollector(doc).OfClass(typeof(DataStorage)).WherePasses(new ExtensibleStorageFilter(SchemaId))
                .Cast<DataStorage>().FirstOrDefault();

    /// <summary>The schema, created on first use (a schema is per Revit session and is saved into each model that uses it).</summary>
    public static Schema GetSchema() => Schema.Lookup(SchemaId) ?? Build();

    private static Schema Build()
    {
        var builder = new SchemaBuilder(SchemaId);
        builder.SetSchemaName("TroyBimToolsSmartAutoDimensionSettings");
        builder.SetDocumentation("Smart Auto-Dimensioner settings for this project: targets, offset (paper inches) and dimension type.");
        builder.SetReadAccessLevel(AccessLevel.Public);
        builder.SetWriteAccessLevel(AccessLevel.Vendor);
        builder.SetVendorId(Vendor);
        builder.AddSimpleField("Version", typeof(int));
        foreach (string field in TargetFields)
        {
            builder.AddSimpleField(field, typeof(bool));
        }

        builder.AddSimpleField("OffsetInches", typeof(double)).SetSpec(SpecTypeId.Number);
        builder.AddSimpleField("DimensionType", typeof(string));
        builder.AddSimpleField("SavedBy", typeof(string));
        return builder.Finish();
    }
}
