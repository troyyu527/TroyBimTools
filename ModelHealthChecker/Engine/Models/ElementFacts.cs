namespace ModelHealthChecker.Engine.Models;

/// <summary>
/// Everything the rule engine needs to know about one element, as plain data (no Revit types), so rules
/// can be tested on snapshots without Revit. Type parameters live once in the element's TypeFacts.
/// </summary>
public sealed record ElementFacts(
    long Id,
    string UniqueId,
    string Category,
    string? BuiltInCategory,
    long? TypeId,
    string? FamilyName,
    string? TypeName,
    string? LevelName,
    bool IsInPlace,
    IReadOnlyList<ParameterFact> Parameters);

/// <summary>An element type (family type, wall type, …) with its type parameters, shared by its instances.</summary>
public sealed record TypeFacts(
    long Id,
    string Category,
    string? FamilyName,
    string Name,
    IReadOnlyList<ParameterFact> Parameters);

/// <summary>One parameter value of an element or of its type.</summary>
/// <param name="Key">Stable identity: "BIP:&lt;BuiltInParameter&gt;", "SP:&lt;GUID&gt;" or "NAME:&lt;name&gt;" (see ParameterKey).</param>
/// <param name="DisplayValue">The value as Revit shows it, with units (AsValueString), or the text for strings.</param>
/// <param name="RawNumber">The internal number for Double, Integer and ElementId storage (Revit internal units).</param>
/// <param name="DataType">The spec's ForgeTypeId, e.g. "autodesk.spec.aec:length-2.0.0"; null when Revit gives none.</param>
public sealed record ParameterFact(
    string Name,
    string Key,
    string StorageType,
    bool HasValue,
    string? DisplayValue,
    double? RawNumber,
    string? DataType,
    bool IsReadOnly);

/// <summary>One Revit warning (doc.GetWarnings()).</summary>
public sealed record WarningFact(string Description, string Severity, IReadOnlyList<long> ElementIds);

/// <summary>A snapshot of a model: the elements of the checked categories, their types, and all warnings.</summary>
public sealed record ModelFacts(
    int SchemaVersion,
    string ModelTitle,
    string RevitVersion,
    DateTime CreatedUtc,
    IReadOnlyList<ElementFacts> Elements,
    IReadOnlyList<TypeFacts> Types,
    IReadOnlyList<WarningFact> Warnings)
{
    public const int CurrentSchemaVersion = 2;
}
