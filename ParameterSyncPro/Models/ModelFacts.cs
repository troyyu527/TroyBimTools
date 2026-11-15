namespace ParameterSyncPro.Models;

/// <summary>
/// A snapshot of what this add-in reads from a model (written by FactDump in a Viewer run), so the logic is
/// tested on real Revit data without a license.
/// </summary>
public sealed record ModelFacts(
    int SchemaVersion,
    string ModelTitle,
    string RevitVersion,
    string? LengthUnitTypeId,
    IReadOnlyList<CategoryFacts> Categories)
{
    public const int CurrentSchema = 1;
}

/// <summary>One category: its element count, its parameter catalog, and sample elements and their types.</summary>
public sealed record CategoryFacts(
    string BuiltInCategory,
    string Name,
    int ElementCount,
    IReadOnlyList<ParameterInfo> Parameters,
    IReadOnlyList<ElementRecord> Elements,
    IReadOnlyList<ElementRecord> Types);
