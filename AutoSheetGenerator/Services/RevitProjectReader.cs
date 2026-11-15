using AutoSheetGenerator.Models;
using Autodesk.Revit.DB;

namespace AutoSheetGenerator.Services;

/// <summary>Reads title blocks, sheets, placeable views and Project Information into a ProjectSnapshot.</summary>
public sealed class RevitProjectReader
{
    /// <summary>Project Information parameters the add-in writes (F5), by key.</summary>
    public static readonly IReadOnlyList<BuiltInParameter> ProjectParameters = new[]
    {
        BuiltInParameter.PROJECT_NUMBER,
        BuiltInParameter.PROJECT_NAME,
        BuiltInParameter.CLIENT_NAME,
        BuiltInParameter.PROJECT_ISSUE_DATE,
    };

    /// <param name="withViewOutlines">
    /// Also read each view's outline on a sheet. Slow (the Step 1 run took about a minute for 302 views), so
    /// the window skips it; placement reads the outlines of the views a list actually places.
    /// </param>
    public ProjectSnapshot Read(Document doc, bool withViewOutlines = false)
    {
        List<ViewSheet> sheets = new FilteredElementCollector(doc).OfClass(typeof(ViewSheet)).Cast<ViewSheet>()
            .Where(s => !s.IsPlaceholder).ToList();

        // Title block instances on sheets: their type, and the sheet area the first of each type covers.
        var instances = new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_TitleBlocks)
            .WhereElementIsNotElementType().Cast<FamilyInstance>().ToList();
        var outlineByType = new Dictionary<long, Box>();
        var titleBlockOfSheet = new Dictionary<long, long>();
        foreach (FamilyInstance instance in instances)
        {
            titleBlockOfSheet.TryAdd(instance.OwnerViewId.Value, instance.Symbol.Id.Value);
            if (!outlineByType.ContainsKey(instance.Symbol.Id.Value)
                && instance.get_BoundingBox(doc.GetElement(instance.OwnerViewId) as View) is { } box)
            {
                outlineByType[instance.Symbol.Id.Value] = new Box(box.Min.X, box.Min.Y, box.Max.X, box.Max.Y);
            }
        }

        List<TitleBlockInfo> titleBlocks = new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_TitleBlocks)
            .WhereElementIsElementType().Cast<FamilySymbol>()
            .Select(s => new TitleBlockInfo(s.Id.Value, s.FamilyName, s.Name, s.IsActive, outlineByType.GetValueOrDefault(s.Id.Value)))
            .OrderBy(t => t.FullName, StringComparer.OrdinalIgnoreCase).ToList();

        List<SheetInfo> sheetInfos = sheets.Select(s => new SheetInfo(s.Id.Value, s.SheetNumber, s.Name,
                titleBlockOfSheet.TryGetValue(s.Id.Value, out long tb) ? tb : null, ParametersOf(s)))
            .OrderBy(s => s.Number, StringComparer.OrdinalIgnoreCase).ToList();

        // Where each view is placed (a viewport's view is on that sheet).
        var placedOn = new Dictionary<long, string>();
        foreach (ViewSheet sheet in sheets)
        {
            foreach (ElementId viewId in sheet.GetAllPlacedViews())
            {
                placedOn.TryAdd(viewId.Value, sheet.SheetNumber);
            }
        }

        List<ViewInfo> views = new FilteredElementCollector(doc).OfClass(typeof(View)).Cast<View>()
            .Where(v => !v.IsTemplate && v is not ViewSheet && v.ViewType is not (ViewType.ProjectBrowser or ViewType.SystemBrowser
                or ViewType.Internal or ViewType.Undefined or ViewType.DrawingSheet))
            .Select(v => new ViewInfo(v.Id.Value, v.Name, v.ViewType.ToString(), placedOn.GetValueOrDefault(v.Id.Value),
                withViewOutlines ? OutlineOf(v) : null))
            .OrderBy(v => v.Name, StringComparer.OrdinalIgnoreCase).ToList();

        ProjectInfo info = doc.ProjectInformation;
        var project = ProjectParameters.ToDictionary(p => p.ToString(), p => info.get_Parameter(p)?.AsString());

        return new ProjectSnapshot(ProjectSnapshot.CurrentSchema, doc.Title, titleBlocks, sheetInfos, views, project);
    }

    /// <summary>A view's outline on a sheet at its scale; null for views without one (e.g. some schedules).</summary>
    private static Box? OutlineOf(View view)
    {
        try
        {
            BoundingBoxUV outline = view.Outline;
            return outline is null ? null : new Box(outline.Min.U, outline.Min.V, outline.Max.U, outline.Max.V);
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException)
        {
            return null;
        }
    }

    /// <summary>The sheet's text parameters by built-in id or name (for the "update existing" comparison).</summary>
    private static IReadOnlyDictionary<string, string?> ParametersOf(ViewSheet sheet)
    {
        var values = new Dictionary<string, string?>();
        foreach (Parameter p in sheet.Parameters)
        {
            if (p.StorageType != StorageType.String)
            {
                continue;
            }

            string? builtIn = (p.Definition as InternalDefinition)?.BuiltInParameter is { } b and not BuiltInParameter.INVALID ? b.ToString() : null;
            values.TryAdd(builtIn is not null ? "BIP:" + builtIn : p.IsShared ? "SP:" + p.GUID.ToString("D") : "NAME:" + p.Definition.Name, p.AsString());
        }

        return values;
    }
}
