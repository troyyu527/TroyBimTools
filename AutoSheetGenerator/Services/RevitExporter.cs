using System.IO;
using AutoSheetGenerator.Models;
using Autodesk.Revit.DB;

namespace AutoSheetGenerator.Services;

/// <summary>
/// Exports sheets to PDF and DWG with Revit's own exporters (F10): Document.Export with PDFExportOptions
/// (Revit 2022+, no printer driver) and DWGExportOptions. Each PDF is exported on its own, so the file gets
/// the name from FileNameRule; a combined PDF is one export of all sheets. DWG uses the project's first
/// DWG export setup when it has one (plan question P2), else Revit's defaults. Viewer mode refuses exports
/// (Step 1, S1-5), so the files are checked on the paid day; a refusal is reported per sheet.
/// </summary>
public sealed class RevitExporter
{
    public ExportResult Export(Document doc, string folder, IReadOnlyList<ExportItem> items, ExportOptions options)
    {
        refused = false;
        Directory.CreateDirectory(folder);
        var files = new List<string>();
        var failures = new List<string>();

        if (options.Pdf && options.CombinePdf)
        {
            Try("Combined PDF", () =>
            {
                var pdf = new PDFExportOptions { Combine = true, FileName = options.CombinedName };
                return doc.Export(folder, items.Select(i => new ElementId(i.SheetId)).ToList(), pdf) ? Path.Combine(folder, options.CombinedName + ".pdf") : null;
            });
        }
        else if (options.Pdf)
        {
            foreach (ExportItem item in items)
            {
                Try($"{item.Number} PDF", () =>
                {
                    var pdf = new PDFExportOptions { Combine = true, FileName = item.FileName };
                    return doc.Export(folder, new List<ElementId> { new(item.SheetId) }, pdf) ? Path.Combine(folder, item.FileName + ".pdf") : null;
                });
            }
        }

        if (options.Dwg)
        {
            DWGExportOptions dwg = DwgOptions(doc);
            foreach (ExportItem item in items)
            {
                Try($"{item.Number} DWG", () =>
                    doc.Export(folder, item.FileName, new List<ElementId> { new(item.SheetId) }, dwg) ? Path.Combine(folder, item.FileName + ".dwg") : null);
            }
        }

        return new ExportResult(files, failures);

        void Try(string label, Func<string?> export)
        {
            if (refused)
            {
                return; // Revit refused exporting in this session: don't try (and list) every other sheet
            }

            try
            {
                if (export() is { } file)
                {
                    files.Add(file);
                }
                else
                {
                    failures.Add($"{label}: Revit reported the export failed");
                }
            }
            catch (Autodesk.Revit.Exceptions.InvalidOperationException ex)
            {
                // Revit refuses exporting as such (seen: Viewer mode, "Exporting is not allowed in the current
                // application mode"); the API has no property to ask beforehand, so stop at the first refusal.
                refused = true;
                failures.Add($"Revit refused to export: {ex.Message} In Revit's Viewer mode exporting needs a license. Nothing was exported.");
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException ex)
            {
                failures.Add($"{label}: {ex.Message}");
            }
        }
    }

    private bool refused;

    /// <summary>The project's first DWG export setup, or Revit's defaults.</summary>
    private static DWGExportOptions DwgOptions(Document doc)
    {
        ExportDWGSettings? setup = new FilteredElementCollector(doc).OfClass(typeof(ExportDWGSettings)).Cast<ExportDWGSettings>()
            .OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase).FirstOrDefault();
        return setup?.GetDWGExportOptions() ?? new DWGExportOptions();
    }
}
