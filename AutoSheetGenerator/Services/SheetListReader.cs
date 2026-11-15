using System.IO;
using System.Text;
using AutoSheetGenerator.Models;
using ClosedXML.Excel;

namespace AutoSheetGenerator.Services;

/// <summary>
/// Reads a sheet list (F2) from .xlsx (the first worksheet) or .csv (comma or semicolon, quotes allowed)
/// into a SheetTable: the first non-empty row is the header row, every later row is data.
/// </summary>
public sealed class SheetListReader : ISheetListSource
{
    public SheetTable Read(string path) =>
        Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".xlsx" => ReadXlsx(path),
            ".csv" => ReadCsv(File.ReadAllText(path, Encoding.UTF8)),
            var other => throw new InvalidDataException($"Use an .xlsx or .csv file, not \"{other}\"."),
        };

    private static SheetTable ReadXlsx(string path)
    {
        using var workbook = new XLWorkbook(path);
        IXLWorksheet sheet = workbook.Worksheet(1);
        int lastRow = sheet.LastRowUsed()?.RowNumber() ?? 0;
        int lastColumn = sheet.LastColumnUsed()?.ColumnNumber() ?? 0;
        var rows = Enumerable.Range(1, lastRow)
            .Select(r => (Number: r, Cells: (IReadOnlyList<string>)Enumerable.Range(1, lastColumn).Select(c => sheet.Cell(r, c).GetFormattedString()).ToList()))
            .ToList();
        return ToTable(rows);
    }

    /// <summary>CSV text → table. The delimiter is whichever of ',' and ';' the header line has more of.</summary>
    public static SheetTable ReadCsv(string text)
    {
        string[] lines = text.Replace("\r\n", "\n").Split('\n');
        string headerLine = lines.FirstOrDefault(l => l.Trim().Length > 0) ?? "";
        char delimiter = headerLine.Count(c => c == ';') > headerLine.Count(c => c == ',') ? ';' : ',';
        var rows = new List<(int, IReadOnlyList<string>)>();
        int lineNumber = 0;
        foreach (List<string> fields in ParseCsv(text, delimiter))
        {
            lineNumber++;
            rows.Add((lineNumber, fields));
        }

        return ToTable(rows);
    }

    /// <summary>Records of a CSV text; quoted fields may hold the delimiter, quotes ("") and line breaks.</summary>
    private static IEnumerable<List<string>> ParseCsv(string text, char delimiter)
    {
        var field = new StringBuilder();
        var record = new List<string>();
        bool quoted = false;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < text.Length && text[i + 1] == '"')
                {
                    field.Append('"');
                    i++;
                }
                else if (c == '"')
                {
                    quoted = false;
                }
                else
                {
                    field.Append(c);
                }
            }
            else if (c == '"')
            {
                quoted = true;
            }
            else if (c == delimiter)
            {
                record.Add(field.ToString());
                field.Clear();
            }
            else if (c == '\n' || c == '\r')
            {
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                {
                    i++;
                }

                record.Add(field.ToString());
                field.Clear();
                yield return record;
                record = new List<string>();
            }
            else
            {
                field.Append(c);
            }
        }

        if (field.Length > 0 || record.Count > 0)
        {
            record.Add(field.ToString());
            yield return record;
        }
    }

    /// <summary>
    /// The header row is the first of the top 20 rows whose texts name the required columns (so a title or
    /// notes above the table are skipped); if none does, the first non-empty row.
    /// </summary>
    private static SheetTable ToTable(List<(int Number, IReadOnlyList<string> Cells)> rows)
    {
        int header = rows.Take(20).ToList().FindIndex(r => ColumnMapping.Guess(r.Cells).IsComplete);
        if (header < 0)
        {
            header = rows.FindIndex(r => r.Cells.Any(c => !string.IsNullOrWhiteSpace(c)));
        }

        if (header < 0)
        {
            throw new InvalidDataException("The list is empty.");
        }

        return new SheetTable(rows[header].Cells.Select(c => c.Trim()).ToList(),
            rows.Skip(header + 1).Where(r => r.Cells.Any(c => !string.IsNullOrWhiteSpace(c)))
                .Select(r => new SheetTableRow(r.Number, r.Cells)).ToList());
    }
}
