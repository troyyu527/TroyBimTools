using System.IO;
using System.Text.Json;

namespace AutoSheetGenerator.Models;

/// <summary>
/// What the add-in needs to know about a project before it changes anything: title block types, existing
/// sheets, views that could be placed, and Project Information. Read from Revit by RevitProjectReader;
/// written to JSON (FactDump) so the validation and layout logic is tested on real data without Revit.
/// </summary>
public sealed record ProjectSnapshot(
    int SchemaVersion,
    string ModelTitle,
    IReadOnlyList<TitleBlockInfo> TitleBlocks,
    IReadOnlyList<SheetInfo> Sheets,
    IReadOnlyList<ViewInfo> Views,
    IReadOnlyDictionary<string, string?> ProjectInformation)
{
    public const int CurrentSchema = 1;

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public string ToJson() => JsonSerializer.Serialize(this, Options);

    public static ProjectSnapshot FromJson(string json)
    {
        ProjectSnapshot snapshot = JsonSerializer.Deserialize<ProjectSnapshot>(json, Options)
            ?? throw new InvalidDataException("The snapshot is empty.");
        return snapshot.SchemaVersion == CurrentSchema ? snapshot
            : throw new InvalidDataException($"Snapshot schema {snapshot.SchemaVersion}; this code reads schema {CurrentSchema}.");
    }
}

/// <summary>
/// A title block type, matched by "Family : Type" (F4). <paramref name="Outline"/> is the sheet area one of
/// its instances covers (in feet, sheet coordinates), when the project has one placed.
/// </summary>
public sealed record TitleBlockInfo(long Id, string FamilyName, string TypeName, bool IsActive, Box? Outline)
{
    public string FullName => $"{FamilyName} : {TypeName}";
}

/// <summary>An existing sheet: its number, name, title block type and parameter values by key.</summary>
public sealed record SheetInfo(long Id, string Number, string Name, long? TitleBlockTypeId, IReadOnlyDictionary<string, string?> Parameters);

/// <summary>
/// A view that could go on a sheet: name, kind, the sheet it is already on (a view can be on one sheet
/// only, schedules and legends excepted), and its outline at its own scale (feet on the sheet).
/// </summary>
public sealed record ViewInfo(long Id, string Name, string ViewType, string? PlacedOnSheet, Box? Outline);

/// <summary>A 2D box in feet (Revit's internal unit).</summary>
public sealed record Box(double MinX, double MinY, double MaxX, double MaxY)
{
    public double Width => MaxX - MinX;

    public double Height => MaxY - MinY;
}
