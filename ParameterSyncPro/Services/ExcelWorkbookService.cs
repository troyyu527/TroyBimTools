using ClosedXML.Excel;
using ParameterSyncPro.Models;

namespace ParameterSyncPro.Services;

/// <summary>Reads and writes .xlsx workbooks with ClosedXML, so no Excel installation is needed (N3).</summary>
public sealed class ExcelWorkbookService : IWorkbookService
{
    private static readonly XLColor LockedFill = XLColor.FromHtml("#E9ECEF");
    private static readonly XLColor HeaderFill = XLColor.FromHtml("#D5DAE0");

    /// <summary>
    /// Writes one worksheet per category (F3): headers in row 1, the hidden id row 2, then one row per element.
    /// Key and read-only columns are grey and locked (the sheet is protected without a password, so only the
    /// editable cells can be typed in); Yes/No columns get a dropdown; numbers are in the header's unit.
    /// </summary>
    public void Export(string path, IReadOnlyList<CategorySheet> sheets)
    {
        using var workbook = new XLWorkbook();
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (CategorySheet data in sheets)
        {
            WriteSheet(workbook.AddWorksheet(SheetLayout.SheetName(data.Category.Name, used)), data);
        }

        workbook.SaveAs(path);
    }

    private static void WriteSheet(IXLWorksheet sheet, CategorySheet data)
    {
        int keyCount = SheetLayout.KeyColumns.Count;
        int lastColumn = keyCount + data.Columns.Count;
        int lastRow = SheetLayout.FirstDataRow + data.Rows.Count - 1;

        for (int k = 0; k < keyCount; k++)
        {
            sheet.Cell(SheetLayout.HeaderRow, k + 1).Value = SheetLayout.KeyColumns[k].Header;
            sheet.Cell(SheetLayout.IdRow, k + 1).Value = SheetLayout.KeyColumns[k].Id;
        }

        for (int c = 0; c < data.Columns.Count; c++)
        {
            sheet.Cell(SheetLayout.HeaderRow, keyCount + c + 1).Value = data.Columns[c].Header;
            sheet.Cell(SheetLayout.IdRow, keyCount + c + 1).Value = data.Columns[c].Id;
        }

        // The id row's signature, one column after the last; the import refuses a sheet whose ids don't match it.
        sheet.Cell(SheetLayout.IdRow, lastColumn + 1).Value =
            SheetLayout.Signature(SheetLayout.KeyColumns.Select(k => k.Id).Concat(data.Columns.Select(c => c.Id)));

        int r = SheetLayout.FirstDataRow;
        foreach (SheetRow row in data.Rows)
        {
            sheet.Cell(r, 1).Value = row.UniqueId;
            sheet.Cell(r, 2).Value = row.ElementId;
            sheet.Cell(r, 3).Value = row.FamilyName;
            sheet.Cell(r, 4).Value = row.TypeName;
            for (int c = 0; c < data.Columns.Count; c++)
            {
                if (row.Values.TryGetValue(data.Columns[c].Id, out CellValue? value))
                {
                    IXLCell cell = sheet.Cell(r, keyCount + c + 1);
                    if (value.Number is { } number)
                    {
                        cell.Value = number;
                    }
                    else if (value.Text is { } text)
                    {
                        cell.Value = text;
                    }
                }
            }

            r++;
        }

        IXLRange header = sheet.Range(SheetLayout.HeaderRow, 1, SheetLayout.HeaderRow, lastColumn);
        header.Style.Font.Bold = true;
        header.Style.Fill.BackgroundColor = HeaderFill;
        sheet.Row(SheetLayout.IdRow).Hide();
        sheet.SheetView.Freeze(SheetLayout.IdRow, keyCount);

        if (data.Rows.Count > 0)
        {
            sheet.Range(SheetLayout.FirstDataRow, 1, lastRow, keyCount).Style.Fill.BackgroundColor = LockedFill;
            for (int c = 0; c < data.Columns.Count; c++)
            {
                ExportColumn column = data.Columns[c];
                IXLRange cells = sheet.Range(SheetLayout.FirstDataRow, keyCount + c + 1, lastRow, keyCount + c + 1);
                if (!column.IsWritable)
                {
                    cells.Style.Fill.BackgroundColor = LockedFill;
                    continue;
                }

                cells.Style.Protection.SetLocked(false);
                if (column.UnitLabel is not null)
                {
                    cells.Style.NumberFormat.Format = "0.####";
                }

                if (column.IsYesNo)
                {
                    cells.CreateDataValidation().List("\"Yes,No\"", true);
                }
            }
        }

        sheet.Columns(1, lastColumn).AdjustToContents(SheetLayout.HeaderRow, SheetLayout.HeaderRow);
        sheet.Protect(); // no password: it guards against accidental edits of keys, not against the user
    }

    /// <summary>
    /// Reads a workbook back (F4): every sheet with the hidden id row; the parameter columns by their ids
    /// (columns the user added are ignored); a row per non-empty UniqueId. Sheets without the id row are
    /// reported in <paramref name="problems"/> and skipped.
    /// </summary>
    public IReadOnlyList<ImportedSheet> Read(string path, List<string> problems)
    {
        using var workbook = new XLWorkbook(path);
        var sheets = new List<ImportedSheet>();
        foreach (IXLWorksheet ws in workbook.Worksheets)
        {
            int lastColumn = ws.LastColumnUsed()?.ColumnNumber() ?? 0;
            int lastRow = ws.LastRowUsed()?.RowNumber() ?? 0;
            int uniqueIdColumn = Enumerable.Range(1, lastColumn)
                .FirstOrDefault(c => ws.Cell(SheetLayout.IdRow, c).GetString() == SheetLayout.KeyColumns[0].Id);
            if (uniqueIdColumn == 0)
            {
                problems.Add($"Sheet \"{ws.Name}\" has no Parameter Sync id row; skipped.");
                continue;
            }

            List<string> idCells = Enumerable.Range(1, lastColumn).Select(c => ws.Cell(SheetLayout.IdRow, c).GetString()).ToList();
            string? signature = idCells.FirstOrDefault(i => i.StartsWith(SheetLayout.SignaturePrefix, StringComparison.Ordinal));
            if (signature != SheetLayout.Signature(idCells))
            {
                problems.Add(signature is null
                    ? $"Sheet \"{ws.Name}\" has no id signature (not exported by this version); export again. Skipped."
                    : $"Sheet \"{ws.Name}\": the hidden id row was changed after the export (a column added, removed or re-pointed in row 2); export again. Skipped.");
                continue;
            }

            var columns = new List<(int Index, ImportedColumn Column)>();
            for (int c = 1; c <= lastColumn; c++)
            {
                if (SheetLayout.ParseColumnId(ws.Cell(SheetLayout.IdRow, c).GetString()) is { } id)
                {
                    string header = ws.Cell(SheetLayout.HeaderRow, c).GetString();
                    columns.Add((c, new ImportedColumn(id.Key, id.IsType, header, ImportedColumn.UnitOf(header))));
                }
            }

            var rows = new List<ImportedRow>();
            for (int r = SheetLayout.FirstDataRow; r <= lastRow; r++)
            {
                string uniqueId = ws.Cell(r, uniqueIdColumn).GetString().Trim();
                if (uniqueId.Length == 0)
                {
                    continue;
                }

                var cells = new Dictionary<string, CellValue>();
                foreach ((int index, ImportedColumn column) in columns)
                {
                    IXLCell cell = ws.Cell(r, index);
                    cells[column.Id] = cell.IsEmpty() ? CellValue.Empty
                        : cell.DataType == XLDataType.Number ? CellValue.Of(cell.GetDouble())
                        : CellValue.Of(cell.GetString());
                }

                rows.Add(new ImportedRow(r, uniqueId, cells));
            }

            sheets.Add(new ImportedSheet(ws.Name, columns.Select(c => c.Column).ToList(), rows));
        }

        return sheets;
    }

    /// <summary>The sheet names and, per sheet, the hidden id row and the data row count (for checks).</summary>
    public IReadOnlyList<(string Sheet, IReadOnlyList<string> Ids, int Rows)> Describe(string path)
    {
        using var workbook = new XLWorkbook(path);
        return workbook.Worksheets.Select(ws =>
        {
            int columns = ws.LastColumnUsed()?.ColumnNumber() ?? 0;
            int lastRow = ws.LastRowUsed()?.RowNumber() ?? 0;
            IReadOnlyList<string> ids = Enumerable.Range(1, columns).Select(c => ws.Cell(SheetLayout.IdRow, c).GetString())
                .Where(SheetLayout.IsExportedId).ToList();
            return (ws.Name, ids, Math.Max(0, lastRow - SheetLayout.FirstDataRow + 1));
        }).ToList();
    }
    /// <summary>Writes one sheet: a header row, then the rows as text.</summary>
    public void WriteTable(string path, string sheetName, IReadOnlyList<string> headers, IEnumerable<IReadOnlyList<string?>> rows)
    {
        using var workbook = new XLWorkbook();
        IXLWorksheet sheet = workbook.AddWorksheet(sheetName);
        for (int c = 0; c < headers.Count; c++)
        {
            sheet.Cell(1, c + 1).Value = headers[c];
        }

        int r = 2;
        foreach (IReadOnlyList<string?> row in rows)
        {
            for (int c = 0; c < row.Count; c++)
            {
                sheet.Cell(r, c + 1).Value = row[c];
            }

            r++;
        }

        workbook.SaveAs(path);
    }

    /// <summary>Reads one sheet back: the header row and every following row, as text.</summary>
    public (IReadOnlyList<string> Headers, IReadOnlyList<IReadOnlyList<string>> Rows) ReadTable(string path, string sheetName)
    {
        using var workbook = new XLWorkbook(path);
        IXLWorksheet sheet = workbook.Worksheet(sheetName);
        int columns = sheet.LastColumnUsed()?.ColumnNumber() ?? 0;
        int lastRow = sheet.LastRowUsed()?.RowNumber() ?? 0;
        List<string> headers = Enumerable.Range(1, columns).Select(c => sheet.Cell(1, c).GetString()).ToList();
        var rows = new List<IReadOnlyList<string>>();
        for (int r = 2; r <= lastRow; r++)
        {
            rows.Add(Enumerable.Range(1, columns).Select(c => sheet.Cell(r, c).GetString()).ToList());
        }

        return (headers, rows);
    }
}
