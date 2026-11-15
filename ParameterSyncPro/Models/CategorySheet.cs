namespace ParameterSyncPro.Models;

/// <summary>What Export writes for one category: its columns and one row per element (F3).</summary>
public sealed record CategorySheet(CategoryInfo Category, IReadOnlyList<ExportColumn> Columns, IReadOnlyList<SheetRow> Rows);

/// <summary>
/// One parameter column. <paramref name="UnitLabel"/> is the unit the numbers are written in (e.g. "Feet",
/// "Millimeters"), null for text and plain numbers; <paramref name="IsYesNo"/> gets a Yes/No dropdown.
/// </summary>
public sealed record ExportColumn(ParameterInfo Parameter, string? UnitLabel, bool IsYesNo)
{
    /// <summary>The user's own column name from the mapping (F10); null or blank uses the parameter's name.</summary>
    public string? CustomName { get; init; }

    /// <summary>
    /// What the user sees: "Width [Millimeters]", "Fire Rating (type)", or the custom name; the unit is always
    /// added in brackets, because the import checks it against the project's unit.
    /// </summary>
    public string Header =>
        (string.IsNullOrWhiteSpace(CustomName) ? Parameter.Name + (Parameter.IsType ? " (type)" : "") : CustomName.Trim())
        + (UnitLabel is null ? "" : $" [{UnitLabel}]");

    /// <summary>The hidden ID row's text: "I|BIP:ALL_MODEL_MARK" or "T|BIP:DOOR_FIRE_RATING".</summary>
    public string Id => SheetLayout.ColumnId(Parameter.Key, Parameter.IsType);

    public bool IsWritable => ParameterCatalog.IsWritable(Parameter);
}

/// <summary>
/// One element's row: its keys and, per column id, the value as text or as a number in the column's unit.
/// The type id groups the rows of one type for type parameters (F5); it isn't written to the sheet.
/// </summary>
public sealed record SheetRow(
    string UniqueId,
    long ElementId,
    string? FamilyName,
    string? TypeName,
    IReadOnlyDictionary<string, CellValue> Values,
    long? TypeId = null);

/// <summary>A cell: a number (in the column's display unit) or text; both null means empty.</summary>
public sealed record CellValue(double? Number, string? Text)
{
    public static CellValue Empty { get; } = new(null, null);

    public static CellValue Of(double number) => new(number, null);

    public static CellValue Of(string? text) => new(null, text);
}
