namespace ParameterSyncPro.Models;

/// <summary>
/// An element (or a type) with its parameter values by key. Matched by UniqueId, which survives sessions
/// and worksharing; the ElementId is only shown.
/// </summary>
public sealed record ElementRecord(
    string UniqueId,
    long ElementId,
    long? TypeId,
    string? FamilyName,
    string? TypeName,
    IReadOnlyDictionary<string, ParamValue> Values);

/// <summary>
/// One parameter value: the text Revit shows (string value, or the formatted number), the raw number in
/// Revit's internal units (feet for lengths; the id for ElementId values), and whether it has a value.
/// </summary>
public sealed record ParamValue(string? Text, double? Number, bool HasValue);
