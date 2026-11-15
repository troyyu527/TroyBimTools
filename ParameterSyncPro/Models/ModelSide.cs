namespace ParameterSyncPro.Models;

/// <summary>
/// What the model says about an imported sheet's elements: their category, each column's parameter (null
/// if the category has no such parameter) and current unit, and the current values of the elements found.
/// Elements whose UniqueId wasn't found are simply missing from <paramref name="Rows"/>.
/// </summary>
public sealed record ModelSide(
    CategoryInfo? Category,
    IReadOnlyDictionary<string, ModelColumn> Columns,
    IReadOnlyDictionary<string, SheetRow> Rows);

/// <summary>A column's parameter in the model now, the unit numbers are compared in, and whether it is Yes/No.</summary>
public sealed record ModelColumn(ParameterInfo Parameter, string? UnitLabel, bool IsYesNo);
