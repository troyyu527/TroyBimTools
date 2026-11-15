using AutoSheetGenerator.Models;
using ClosedXML.Excel;

namespace AutoSheetGenerator.Services;

/// <summary>
/// Writes a starter sheet list for the open model: the headers the reader recognises, and a few example
/// rows that use the model's real title blocks and free views, so a user can fill it in and load it back.
/// </summary>
public sealed class SheetListTemplate
{
    public static readonly string[] Headers = { "Sheet Number", "Sheet Name", "Title Block", "Views", "Drawn By", "Checked By" };

    /// <summary>
    /// "Start from this model": the model's own drawing register — every existing sheet with its number, name,
    /// title block, placed views, Drawn By and Checked By — then blank rows for new sheets. Loaded back with
    /// "Update sheets whose number exists" on, unchanged rows do nothing, edited rows update their sheet and new
    /// rows create sheets.
    /// </summary>
    public void WriteRegister(string path, ProjectSnapshot project)
    {
        var titleBlocks = project.TitleBlocks.ToDictionary(t => t.Id, t => t.FullName);
        var nameCount = project.Views.GroupBy(v => v.Name).ToDictionary(g => g.Key, g => g.Count());
        var viewsOn = project.Views.Where(v => v.PlacedOnSheet is not null && v.ViewType is not ("Schedule" or "Legend"))
            .GroupBy(v => v.PlacedOnSheet!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => string.Join("; ", g.Select(v => nameCount[v.Name] > 1 ? $"{v.ViewType}: {v.Name}" : v.Name)),
                StringComparer.OrdinalIgnoreCase);

        using var workbook = new XLWorkbook();
        IXLWorksheet sheet = workbook.AddWorksheet("Drawing register");
        sheet.Cell(1, 1).Value = $"Drawing register of {project.ModelTitle} — edit names, add rows for new sheets, then load it back";
        sheet.Cell(1, 1).Style.Font.Italic = true;
        for (int c = 0; c < Headers.Length; c++)
        {
            sheet.Cell(3, c + 1).Value = Headers[c];
            sheet.Cell(3, c + 1).Style.Font.Bold = true;
        }

        int r = 4;
        foreach (SheetInfo s in project.Sheets)
        {
            sheet.Cell(r, 1).Value = s.Number;
            sheet.Cell(r, 2).Value = s.Name;
            sheet.Cell(r, 3).Value = s.TitleBlockTypeId is { } tb && titleBlocks.TryGetValue(tb, out string? name) ? name : "";
            sheet.Cell(r, 4).Value = viewsOn.GetValueOrDefault(s.Number) ?? "";
            sheet.Cell(r, 5).Value = s.Parameters.GetValueOrDefault("BIP:SHEET_DRAWN_BY") ?? "";
            sheet.Cell(r, 6).Value = s.Parameters.GetValueOrDefault("BIP:SHEET_CHECKED_BY") ?? "";
            r++;
        }

        // A light fill marks the rows to fill in for new sheets.
        sheet.Range(r, 1, r + 4, Headers.Length).Style.Fill.BackgroundColor = XLColor.FromHtml("#F1F8F1");
        sheet.Columns(1, Headers.Length).AdjustToContents(3, Math.Max(3, r - 1));
        WriteReference(workbook, project, nameCount);
        workbook.SaveAs(path);
    }

    public void Write(string path, ProjectSnapshot project)
    {
        string titleBlock = project.TitleBlocks.FirstOrDefault(t => t.Outline is not null)?.FullName
                            ?? project.TitleBlocks.FirstOrDefault()?.FullName ?? "Family : Type";
        var nameCount = project.Views.GroupBy(v => v.Name).ToDictionary(g => g.Key, g => g.Count());
        List<string> freeViews = project.Views
            .Where(v => v.PlacedOnSheet is null && nameCount[v.Name] == 1 && v.ViewType is "FloorPlan" or "CeilingPlan" or "Section" or "Elevation")
            .Select(v => v.Name).Take(3).ToList();
        string NextNumber(int i)
        {
            string candidate = $"NEW-{i:000}";
            return project.Sheets.Any(s => string.Equals(s.Number, candidate, StringComparison.OrdinalIgnoreCase)) ? $"NEW-{i + 100:000}" : candidate;
        }

        using var workbook = new XLWorkbook();
        IXLWorksheet sheet = workbook.AddWorksheet("Sheet list");
        sheet.Cell(1, 1).Value = $"Sheet list for {project.ModelTitle} — one row per sheet; Views: names separated by \";\"";
        sheet.Cell(1, 1).Style.Font.Italic = true;
        for (int c = 0; c < Headers.Length; c++)
        {
            sheet.Cell(3, c + 1).Value = Headers[c];
            sheet.Cell(3, c + 1).Style.Font.Bold = true;
        }

        for (int i = 0; i < 3; i++)
        {
            sheet.Cell(4 + i, 1).Value = NextNumber(i + 1);
            sheet.Cell(4 + i, 2).Value = $"Example sheet {i + 1}";
            sheet.Cell(4 + i, 3).Value = titleBlock;
            sheet.Cell(4 + i, 4).Value = i < freeViews.Count ? freeViews[i] : "";
        }

        sheet.Columns(1, Headers.Length).AdjustToContents(3, 6);
        WriteReference(workbook, project, nameCount);
        workbook.SaveAs(path);
    }

    /// <summary>Reference lists on a second worksheet (the reader reads only the first), for copying into the list.</summary>
    private static void WriteReference(XLWorkbook workbook, ProjectSnapshot project, Dictionary<string, int> nameCount)
    {
        IXLWorksheet reference = workbook.AddWorksheet("Title blocks and views");
        reference.Cell(1, 1).Value = "Title blocks in this model";
        reference.Cell(1, 2).Value = "Views not yet on a sheet";
        reference.Row(1).Style.Font.Bold = true;
        for (int i = 0; i < project.TitleBlocks.Count; i++)
        {
            reference.Cell(i + 2, 1).Value = project.TitleBlocks[i].FullName;
        }

        List<ViewInfo> unplaced = project.Views.Where(v => v.PlacedOnSheet is null && v.ViewType is not ("Schedule" or "ThreeD" or "Rendering" or "Walkthrough")).ToList();
        for (int i = 0; i < unplaced.Count; i++)
        {
            ViewInfo v = unplaced[i];
            reference.Cell(i + 2, 2).Value = nameCount[v.Name] > 1 ? $"{v.ViewType}: {v.Name}" : v.Name; // the form the reader needs when names repeat
        }

        reference.Columns(1, 2).AdjustToContents();
    }
}
