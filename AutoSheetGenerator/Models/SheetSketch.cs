namespace AutoSheetGenerator.Models;

/// <summary>
/// The layout sketch of a sheet still to be made (F11): the title block's outline, its drawing area, and a
/// box per planned view where ViewPlacement will put it. Pure, so the window can draw it without Revit.
/// </summary>
public sealed record SheetSketch(Box TitleBlock, Box DrawingArea, IReadOnlyList<SketchView> Views, bool OutlineIsKnown)
{
    /// <summary>A 34 x 22 in sheet, used when no sheet in the project uses the row's title block yet.</summary>
    public static readonly Box DefaultOutline = new(0, 0, 34 / 12.0, 22 / 12.0);

    /// <summary>
    /// The sketch for a validated row: its title block's outline if a sheet in the project has one (else a
    /// D-size placeholder), and each view's outline at its scale where known, else a box filling 80% of its
    /// column.
    /// </summary>
    public static SheetSketch For(ValidatedRow row)
    {
        Box outline = row.TitleBlock?.Outline ?? DefaultOutline;
        Box area = ViewPlacement.DrawingArea(outline);
        IReadOnlyList<(double X, double Y)> centers = ViewPlacement.Centers(outline, row.ViewsToPlace.Count);
        double column = area.Width / Math.Max(1, row.ViewsToPlace.Count);

        var views = row.ViewsToPlace.Select((v, i) =>
        {
            double w = v.Outline?.Width ?? 0.8 * column, h = v.Outline?.Height ?? 0.8 * area.Height;
            return new SketchView(v.Name, new Box(centers[i].X - w / 2, centers[i].Y - h / 2, centers[i].X + w / 2, centers[i].Y + h / 2),
                v.Outline is not null);
        }).ToList();
        return new SheetSketch(outline, area, views, row.TitleBlock?.Outline is not null);
    }
}

/// <summary>A planned view in the sketch: its name, its box, and whether the size is the view's real size.</summary>
public sealed record SketchView(string Name, Box Box, bool SizeIsKnown);
