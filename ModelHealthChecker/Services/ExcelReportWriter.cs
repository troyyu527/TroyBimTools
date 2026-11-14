using System.Globalization;
using ClosedXML.Excel;
using ModelHealthChecker.Engine.Models;

namespace ModelHealthChecker.Services;

/// <summary>Writes a scan report to a file.</summary>
public interface IReportWriter
{
    void Write(ScanResult scan, string path);
}

/// <summary>
/// Writes a scan to .xlsx (F7): a Summary sheet, then one sheet per severity with every issue. Needs no
/// Excel installation (ClosedXML).
/// </summary>
public sealed class ExcelReportWriter : IReportWriter
{
    internal static readonly string[] IssueColumns =
    {
        "Element ID", "Unique ID", "Category", "Family", "Type", "Level", "Parameter", "Problem", "Detail", "Value",
        "Rule", "Kind", "Type parameter", "Fix value",
    };

    public void Write(ScanResult scan, string path)
    {
        using var book = new XLWorkbook();
        WriteSummary(book.AddWorksheet("Summary"), scan);
        foreach (Severity severity in new[] { Severity.Critical, Severity.Warning, Severity.Info })
        {
            WriteIssues(book.AddWorksheet(severity.ToString()), scan.Issues.Where(i => i.Severity == severity).ToList());
        }

        book.SaveAs(path);
    }

    private static void WriteSummary(IXLWorksheet sheet, ScanResult scan)
    {
        (string Label, object Value)[] rows =
        {
            ("Model", scan.ModelTitle),
            ("Revit", scan.RevitVersion),
            ("Scope", scan.Scope),
            ("Rules", $"{scan.RuleSetName} {scan.RuleSetVersion}"),
            ("Scanned (UTC)", scan.StartedUtc.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)),
            ("Scan time (s)", Math.Round(scan.DurationMs / 1000.0, 1)),
            ("Checked elements", scan.ElementCount),
            ("Score", scan.Score),
            ("Critical", scan.Counts.Critical),
            ("Warning", scan.Counts.Warning),
            ("Info", scan.Counts.Info),
            ("Rule problems", scan.RuleProblems.Count),
        };

        sheet.Cell(1, 1).Value = "Model health report";
        sheet.Cell(1, 1).Style.Font.SetBold().Font.SetFontSize(14);
        for (int i = 0; i < rows.Length; i++)
        {
            sheet.Cell(i + 3, 1).Value = rows[i].Label;
            sheet.Cell(i + 3, 1).Style.Font.SetBold();
            sheet.Cell(i + 3, 2).Value = XLCellValue.FromObject(rows[i].Value);
        }

        int next = rows.Length + 5;
        if (scan.RuleProblems.Count > 0)
        {
            sheet.Cell(next, 1).Value = "Rule problems";
            sheet.Cell(next, 1).Style.Font.SetBold();
            foreach (RuleProblem problem in scan.RuleProblems)
            {
                next++;
                sheet.Cell(next, 1).Value = problem.Source;
                sheet.Cell(next, 2).Value = problem.Message;
            }
        }

        sheet.Column(1).Width = 20;
        sheet.Column(2).Width = 60;
    }

    private static void WriteIssues(IXLWorksheet sheet, IReadOnlyList<Issue> issues)
    {
        for (int c = 0; c < IssueColumns.Length; c++)
        {
            sheet.Cell(1, c + 1).Value = IssueColumns[c];
        }

        int row = 2;
        foreach (Issue issue in issues)
        {
            object?[] values =
            {
                issue.ElementId, issue.UniqueId, issue.Category, issue.FamilyName, issue.TypeName, issue.LevelName,
                issue.ParameterName, issue.Message, issue.Detail, issue.Value, issue.RuleId, issue.Kind.ToString(),
                issue.IsTypeParameter ? "yes" : "no", issue.FixValue,
            };
            for (int c = 0; c < values.Length; c++)
            {
                sheet.Cell(row, c + 1).Value = XLCellValue.FromObject(values[c]);
            }

            row++;
        }

        IXLRange header = sheet.Range(1, 1, 1, IssueColumns.Length);
        header.Style.Font.SetBold().Fill.SetBackgroundColor(XLColor.FromHtml("#F4F6F8"));
        sheet.SheetView.FreezeRows(1);
        if (issues.Count > 0)
        {
            sheet.Range(1, 1, row - 1, IssueColumns.Length).SetAutoFilter();
        }

        sheet.Columns().AdjustToContents(1, Math.Min(row - 1, 200));
    }
}
