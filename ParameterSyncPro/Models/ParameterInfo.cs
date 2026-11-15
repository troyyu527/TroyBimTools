namespace ParameterSyncPro.Models;

/// <summary>
/// One parameter of a category, as the pickers list it (F2): its key, display name, instance or type,
/// storage type ("String", "Double", "Integer", "ElementId"), spec and display unit, read-only state.
/// </summary>
public sealed record ParameterInfo(
    string Key,
    string Name,
    bool IsType,
    string StorageType,
    string? SpecTypeId,
    string? UnitTypeId,
    bool IsReadOnly);
