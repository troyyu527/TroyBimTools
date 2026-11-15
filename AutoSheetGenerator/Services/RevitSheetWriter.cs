using System.Diagnostics;
using AutoSheetGenerator.Models;
using Autodesk.Revit.DB;

namespace AutoSheetGenerator.Services;

/// <summary>
/// Creates and updates sheets (F5–F7). One call runs one group of jobs as one undo step: a Transaction with
/// a SubTransaction per sheet, so a sheet that fails rolls back alone and leaves no half-made sheet (the
/// concept's orphan-sheet bug). The number is checked against the project before ViewSheet.Create, because
/// Revit creates the sheet before its number is set (S1-4).
/// </summary>
public sealed class RevitSheetWriter
{
    public const string UndoName = "Auto-Sheet batch";

    /// <summary>Runs the jobs (and the Project Information values, if given) as one undo step named <paramref name="undoName"/>.</summary>
    public BatchResult Run(Document doc, IReadOnlyList<SheetJob> jobs, IReadOnlyDictionary<string, string>? projectInformation, string undoName)
    {
        var watch = Stopwatch.StartNew();
        RegenerateMs = ViewportMs = 0;
        var failures = new List<string>();
        var warnings = new List<string>();
        int created = 0, updated = 0, projectValues = 0, viewsPlaced = 0;
        var numbers = new HashSet<string>(new FilteredElementCollector(doc).OfClass(typeof(ViewSheet)).Cast<ViewSheet>()
            .Select(s => s.SheetNumber), StringComparer.OrdinalIgnoreCase);

        using var transaction = new Transaction(doc, undoName);
        transaction.Start();

        if (projectInformation is { Count: > 0 })
        {
            using var sub = new SubTransaction(doc);
            sub.Start();
            projectValues = SetParameters(doc.ProjectInformation, projectInformation, "Project Information", warnings);
            sub.Commit();
        }

        foreach (SheetJob job in jobs)
        {
            using var sub = new SubTransaction(doc);
            sub.Start();
            try
            {
                ViewSheet sheet = job.IsUpdate ? Existing(doc, job) : Create(doc, job, numbers);
                if (!job.IsUpdate || sheet.Name != job.Name)
                {
                    sheet.Name = job.Name;
                }

                SetParameters(sheet, job.Parameters, job.Label, warnings);
                viewsPlaced += PlaceViews(doc, sheet, job, warnings);
                sub.Commit();
                if (job.IsUpdate)
                {
                    updated++;
                }
                else
                {
                    numbers.Add(job.Number);
                    created++;
                }
            }
            catch (Exception ex) when (ex is Autodesk.Revit.Exceptions.ApplicationException or InvalidOperationException)
            {
                sub.RollBack();
                failures.Add($"{job.Label}: {ex.Message}");
            }
        }

        if (created + updated + projectValues == 0)
        {
            transaction.RollBack();
        }
        else
        {
            long beforeCommit = watch.ElapsedMilliseconds;
            if (transaction.Commit() != TransactionStatus.Committed)
            {
                failures.Add("Revit did not commit the batch; nothing was changed");
                return new BatchResult(0, 0, failures, warnings, 0, watch.ElapsedMilliseconds);
            }

            CommitMs = watch.ElapsedMilliseconds - beforeCommit;
        }

        return new BatchResult(created, updated, failures, warnings, projectValues, watch.ElapsedMilliseconds)
        {
            ViewsPlaced = viewsPlaced,
            Detail = $"regenerate {RegenerateMs} ms, viewports {ViewportMs} ms, commit {CommitMs} ms, total {watch.ElapsedMilliseconds} ms",
        };
    }

    /// <summary>
    /// Places the job's views (F8) in equal columns of the title block's drawing area (ViewPlacement). A view
    /// Revit won't add — already on a sheet — is a warning and isn't moved; so is a view too big for its column.
    /// </summary>
    // Where placement time goes (Step 5 finding: about 2.5 s per view); reported in the batch detail.
    [ThreadStatic] private static long RegenerateMs;
    [ThreadStatic] private static long ViewportMs;
    [ThreadStatic] private static long CommitMs;

    private static int PlaceViews(Document doc, ViewSheet sheet, SheetJob job, List<string> warnings)
    {
        if (job.ViewIds.Count == 0)
        {
            return 0;
        }

        var regen = Stopwatch.StartNew();
        doc.Regenerate(); // the new title block has no bounding box until the model regenerates
        RegenerateMs += regen.ElapsedMilliseconds;
        Box? titleBlock = new FilteredElementCollector(doc, sheet.Id).OfCategory(BuiltInCategory.OST_TitleBlocks)
            .FirstElement()?.get_BoundingBox(sheet) is { } b ? new Box(b.Min.X, b.Min.Y, b.Max.X, b.Max.Y) : null;
        if (titleBlock is null)
        {
            warnings.Add($"{job.Label}: no title block outline, views not placed");
            return 0;
        }

        IReadOnlyList<(double X, double Y)> centers = ViewPlacement.Centers(titleBlock, job.ViewIds.Count);
        int placed = 0;
        for (int i = 0; i < job.ViewIds.Count; i++)
        {
            var viewId = new ElementId(job.ViewIds[i]);
            var point = new XYZ(centers[i].X, centers[i].Y, 0);
            string name = doc.GetElement(viewId)?.Name ?? job.ViewIds[i].ToString();
            if (doc.GetElement(viewId) is ViewSchedule)
            {
                ScheduleSheetInstance.Create(doc, sheet.Id, viewId, point);
                placed++;
                continue;
            }

            if (!Viewport.CanAddViewToSheet(doc, sheet.Id, viewId))
            {
                warnings.Add($"{job.Label}: view \"{name}\" can't be added (already on a sheet?); not moved");
                continue;
            }

            var create = Stopwatch.StartNew();
            Viewport viewport = Viewport.Create(doc, sheet.Id, viewId, point);
            ViewportMs += create.ElapsedMilliseconds;
            placed++;
            Outline outline = viewport.GetBoxOutline();
            var size = new Box(outline.MinimumPoint.X, outline.MinimumPoint.Y, outline.MaximumPoint.X, outline.MaximumPoint.Y);
            if (!ViewPlacement.Fits(titleBlock, job.ViewIds.Count, size))
            {
                warnings.Add($"{job.Label}: view \"{name}\" is larger than its space on the sheet; check its scale");
            }
        }

        return placed;
    }

    private static ViewSheet Existing(Document doc, SheetJob job) =>
        doc.GetElement(new ElementId(job.ExistingSheetId!.Value)) as ViewSheet
        ?? throw new InvalidOperationException("The sheet to update is not in the model any more");

    private static ViewSheet Create(Document doc, SheetJob job, HashSet<string> numbers)
    {
        if (numbers.Contains(job.Number))
        {
            throw new InvalidOperationException($"Sheet number \"{job.Number}\" exists (made since the preview?)");
        }

        if (doc.GetElement(new ElementId(job.TitleBlockId)) is not FamilySymbol titleBlock)
        {
            throw new InvalidOperationException("The title block type is not in the model any more");
        }

        if (!titleBlock.IsActive)
        {
            titleBlock.Activate();
        }

        ViewSheet sheet = ViewSheet.Create(doc, titleBlock.Id);
        sheet.SheetNumber = job.Number;
        return sheet;
    }

    /// <summary>
    /// Sets text values by key ("BIP:…", "SP:…", "NAME:…"); a parameter the element doesn't have, or can't
    /// take, is a warning, not a failure. Returns how many were set.
    /// </summary>
    private static int SetParameters(Element element, IReadOnlyDictionary<string, string> values, string label, List<string> warnings)
    {
        int set = 0;
        foreach ((string key, string value) in values)
        {
            Parameter? parameter = Find(element, key);
            string name = key[(key.IndexOf(':') + 1)..];
            if (parameter is null)
            {
                warnings.Add($"{label}: no parameter \"{name}\"");
                continue;
            }

            if (parameter.IsReadOnly)
            {
                warnings.Add($"{label}: \"{name}\" is read-only");
                continue;
            }

            bool ok = parameter.StorageType == StorageType.String ? parameter.Set(value) : parameter.SetValueString(value);
            if (ok)
            {
                set++;
            }
            else
            {
                warnings.Add($"{label}: \"{name}\" refused \"{value}\"");
            }
        }

        return set;
    }

    private static Parameter? Find(Element element, string key)
    {
        if (key.StartsWith("BIP:", StringComparison.Ordinal) && Enum.TryParse(key[4..], out BuiltInParameter bip))
        {
            return element.get_Parameter(bip);
        }

        if (key.StartsWith("SP:", StringComparison.Ordinal) && Guid.TryParse(key[3..], out Guid guid))
        {
            return element.get_Parameter(guid);
        }

        return key.StartsWith("NAME:", StringComparison.Ordinal) ? element.LookupParameter(key[5..]) : null;
    }
}
