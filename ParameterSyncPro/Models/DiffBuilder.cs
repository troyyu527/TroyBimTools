using System.Globalization;

namespace ParameterSyncPro.Models;

/// <summary>
/// Compares an imported sheet with the model (F4, F5, F8). Pure, and the riskiest logic of the add-in, so it
/// carries the largest test group. It never decides to change anything; it only labels each cell.
/// </summary>
public static class DiffBuilder
{
    public static IReadOnlyList<DiffRow> Build(ImportedSheet sheet, ModelSide model, CultureInfo culture)
    {
        var result = new List<DiffRow>();
        var typeCells = new List<(ImportedColumn Column, ModelColumn Model, ImportedRow Row, SheetRow Element, ParseResult Parsed)>();

        // A UniqueId on several rows (a copied row) is ambiguous: which value is meant? None of its rows is used.
        var duplicates = sheet.Rows.GroupBy(r => r.UniqueId, StringComparer.Ordinal).Where(g => g.Count() > 1)
            .ToDictionary(g => g.Key, g => string.Join(", ", g.Select(r => r.RowNumber)), StringComparer.Ordinal);

        foreach (ImportedRow row in sheet.Rows)
        {
            if (duplicates.TryGetValue(row.UniqueId, out string? rowNumbers))
            {
                model.Rows.TryGetValue(row.UniqueId, out SheetRow? same);
                result.Add(new DiffRow(sheet.Name, row.RowNumber, row.UniqueId, same?.ElementId, same?.TypeId, same?.FamilyName,
                    same?.TypeName, null, "(element)", CellValue.Empty, null, DiffStatus.DuplicateRow,
                    $"This element is on rows {rowNumbers}; keep one row and import again"));
                continue;
            }

            if (!model.Rows.TryGetValue(row.UniqueId, out SheetRow? element))
            {
                result.Add(new DiffRow(sheet.Name, row.RowNumber, row.UniqueId, null, null, null, null, null, "(element)",
                    CellValue.Empty, null, DiffStatus.NotFound, "No element with this UniqueId in the model (deleted since the export?)"));
                continue;
            }

            foreach (ImportedColumn column in sheet.Columns)
            {
                CellValue cell = row.Cells.GetValueOrDefault(column.Id) ?? CellValue.Empty;
                if (!model.Columns.TryGetValue(column.Id, out ModelColumn? modelColumn))
                {
                    result.Add(Row(sheet, row, element, null, column.Header, CellValue.Empty, null, DiffStatus.NotFound,
                        $"The category has no parameter {column.Key}"));
                    continue;
                }

                if (!element.Values.TryGetValue(column.Id, out CellValue? current))
                {
                    result.Add(Row(sheet, row, element, modelColumn.Parameter, column.Header, CellValue.Empty, null, DiffStatus.NotFound,
                        "This element doesn't have the parameter"));
                    continue;
                }

                // Empty in the workbook and empty in the model is no change (a number with no value exports as
                // an empty cell); only an empty cell where the model has a value asks for a change.
                ParseResult parsed = IsEmpty(cell) && IsEmpty(current) ? ParseResult.Valid(CellValue.Empty)
                    : column.HeaderUnit == modelColumn.UnitLabel
                        ? ValueParser.Parse(cell, modelColumn.Parameter.StorageType, modelColumn.IsYesNo, culture)
                        : ParseResult.Invalid($"The header's unit is {column.HeaderUnit ?? "none"}, the project now uses {modelColumn.UnitLabel ?? "none"}; export again");

                if (column.IsType)
                {
                    typeCells.Add((column, modelColumn, row, element, parsed));
                    continue;
                }

                result.Add(Judge(sheet, row, element, modelColumn, column.Header, current, parsed));
            }
        }

        result.AddRange(TypeRows(sheet, typeCells));
        return result;
    }

    /// <summary>One instance cell: Ok, Update, Invalid or Read-only.</summary>
    private static DiffRow Judge(ImportedSheet sheet, ImportedRow row, SheetRow element, ModelColumn column, string header,
        CellValue current, ParseResult parsed)
    {
        if (!parsed.IsValid)
        {
            return Row(sheet, row, element, column.Parameter, header, current, null, DiffStatus.InvalidValue, parsed.Error);
        }

        if (ValueParser.Same(current, parsed.Value!))
        {
            return Row(sheet, row, element, column.Parameter, header, current, parsed.Value, DiffStatus.Ok, null);
        }

        return ParameterCatalog.IsWritable(column.Parameter)
            ? Row(sheet, row, element, column.Parameter, header, current, parsed.Value, DiffStatus.Update, null)
            : Row(sheet, row, element, column.Parameter, header, current, parsed.Value, DiffStatus.ReadOnly, "Read-only: the change is not applied");
    }

    /// <summary>
    /// Type parameters (F5): one row per type and column. All of a type's rows must ask for the same value;
    /// if they don't, the row is a Type conflict and nothing is applied for it.
    /// </summary>
    private static IEnumerable<DiffRow> TypeRows(ImportedSheet sheet,
        List<(ImportedColumn Column, ModelColumn Model, ImportedRow Row, SheetRow Element, ParseResult Parsed)> cells)
    {
        foreach (var group in cells.GroupBy(c => (c.Column.Id, c.Element.TypeId)))
        {
            var first = group.First();
            CellValue current = first.Element.Values[first.Column.Id];
            int instances = group.Count();

            var invalid = group.FirstOrDefault(c => !c.Parsed.IsValid);
            if (invalid.Parsed is not null && !invalid.Parsed.IsValid)
            {
                yield return Row(sheet, invalid.Row, invalid.Element, first.Model.Parameter, first.Column.Header, current, null,
                    DiffStatus.InvalidValue, $"Row {invalid.Row.RowNumber}: {invalid.Parsed.Error}") with { Instances = instances };
                continue;
            }

            List<CellValue> asked = group.Select(c => c.Parsed.Value!).ToList();
            List<CellValue> distinct = asked.Aggregate(new List<CellValue>(), (list, v) =>
            {
                if (!list.Any(d => ValueParser.Same(d, v)))
                {
                    list.Add(v);
                }

                return list;
            });

            if (distinct.Count > 1)
            {
                string values = string.Join(", ", distinct.Select(v => $"\"{ValueParser.Show(v)}\""));
                yield return Row(sheet, first.Row, first.Element, first.Model.Parameter, first.Column.Header, current, null,
                    DiffStatus.TypeConflict, $"Rows of this type ask for {values}; edit them to agree") with { Instances = instances };
                continue;
            }

            DiffRow judged = Judge(sheet, first.Row, first.Element, first.Model, first.Column.Header, current, ParseResult.Valid(distinct[0]));
            yield return judged with { Instances = instances };
        }
    }

    private static bool IsEmpty(CellValue v) => v.Number is null && string.IsNullOrEmpty(v.Text);

    private static DiffRow Row(ImportedSheet sheet, ImportedRow row, SheetRow element, ParameterInfo? parameter, string header,
        CellValue current, CellValue? newValue, DiffStatus status, string? message) =>
        new(sheet.Name, row.RowNumber, row.UniqueId, element.ElementId, element.TypeId, element.FamilyName, element.TypeName,
            parameter, header, current, newValue, status, message);
}
