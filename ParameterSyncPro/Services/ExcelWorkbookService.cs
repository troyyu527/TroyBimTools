using ClosedXML.Excel;

namespace ParameterSyncPro.Services;

/// <summary>Reads and writes .xlsx workbooks with ClosedXML, so no Excel installation is needed (N3).</summary>
public sealed class ExcelWorkbookService
{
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
