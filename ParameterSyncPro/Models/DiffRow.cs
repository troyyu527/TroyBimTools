namespace ParameterSyncPro.Models;

/// <summary>The status of one preview row (F4).</summary>
public enum DiffStatus
{
    /// <summary>The workbook value equals the model's.</summary>
    Ok,

    /// <summary>A valid new value: applied if ticked.</summary>
    Update,

    /// <summary>The text can't be used for this parameter (or the unit changed since the export).</summary>
    InvalidValue,

    /// <summary>The value differs but the parameter can't be written (read-only or an ElementId value).</summary>
    ReadOnly,

    /// <summary>The UniqueId isn't in the model (deleted since the export, F8), or the parameter isn't there.</summary>
    NotFound,

    /// <summary>Rows of one type ask for different values of a type parameter (F5); nothing is applied.</summary>
    TypeConflict,

    /// <summary>The same UniqueId is on more than one row (a copied row); none of them is applied.</summary>
    DuplicateRow,
}

/// <summary>
/// One preview row: an instance parameter of one element, or a type parameter of one type (then
/// <paramref name="Instances"/> says how many elements share it). <paramref name="NewValue"/> is the parsed
/// workbook value (null when it couldn't be parsed); <paramref name="Message"/> explains anything but Ok.
/// </summary>
public sealed record DiffRow(
    string Sheet,
    int SheetRow,
    string UniqueId,
    long? ElementId,
    long? TypeId,
    string? FamilyName,
    string? TypeName,
    ParameterInfo? Parameter,
    string ColumnHeader,
    CellValue Current,
    CellValue? NewValue,
    DiffStatus Status,
    string? Message,
    int Instances = 1);
