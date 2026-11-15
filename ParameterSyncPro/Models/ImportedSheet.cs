namespace ParameterSyncPro.Models;

/// <summary>One worksheet as read back from a workbook (F4): its parameter columns and its rows by UniqueId.</summary>
public sealed record ImportedSheet(string Name, IReadOnlyList<ImportedColumn> Columns, IReadOnlyList<ImportedRow> Rows);

/// <summary>
/// A parameter column found by its hidden id: key, instance or type, and the unit named in the header
/// ("Width [Feet]" → "Feet"), so a change of project units since the export is caught.
/// </summary>
public sealed record ImportedColumn(string Key, bool IsType, string Header, string? HeaderUnit)
{
    public string Id => SheetLayout.ColumnId(Key, IsType);

    /// <summary>"Width (type) [Feet]" → "Feet"; null without brackets.</summary>
    public static string? UnitOf(string header)
    {
        int open = header.LastIndexOf('[');
        return open >= 0 && header.EndsWith(']') ? header[(open + 1)..^1] : null;
    }
}

/// <summary>A data row: its row number in the sheet (for messages), its UniqueId, and its cells by column id.</summary>
public sealed record ImportedRow(int RowNumber, string UniqueId, IReadOnlyDictionary<string, CellValue> Cells);
