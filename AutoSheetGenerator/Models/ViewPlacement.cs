namespace AutoSheetGenerator.Models;

/// <summary>
/// Where views go on a sheet (F8). Pure layout math on plain boxes in feet, so it is tested without Revit.
/// The drawing area is the title block's outline less its title strip — a fixed rule, because Revit doesn't
/// expose a title block's drawing area: <see cref="TitleStripFraction"/> of the width on the right of a
/// landscape sheet, of the height at the bottom of a portrait one, and a small margin all round. Several
/// views share the area in equal columns, each centered in its column.
/// </summary>
public static class ViewPlacement
{
    /// <summary>The share of the sheet the title strip takes (right side if landscape, bottom if portrait).</summary>
    public const double TitleStripFraction = 0.15;

    /// <summary>The margin inside the outline, as a share of the shorter side.</summary>
    public const double MarginFraction = 0.03;

    /// <summary>The drawing area of a title block whose outline on the sheet is <paramref name="titleBlock"/>.</summary>
    public static Box DrawingArea(Box titleBlock)
    {
        double margin = MarginFraction * Math.Min(titleBlock.Width, titleBlock.Height);
        bool landscape = titleBlock.Width >= titleBlock.Height;
        double right = titleBlock.MaxX - margin - (landscape ? TitleStripFraction * titleBlock.Width : 0);
        double bottom = titleBlock.MinY + margin + (landscape ? 0 : TitleStripFraction * titleBlock.Height);
        return new Box(titleBlock.MinX + margin, bottom, right, titleBlock.MaxY - margin);
    }

    /// <summary>The viewport centers for <paramref name="count"/> views: equal columns across the drawing area.</summary>
    public static IReadOnlyList<(double X, double Y)> Centers(Box titleBlock, int count)
    {
        if (count <= 0)
        {
            return Array.Empty<(double, double)>();
        }

        Box area = DrawingArea(titleBlock);
        double column = area.Width / count;
        double y = (area.MinY + area.MaxY) / 2;
        return Enumerable.Range(0, count).Select(i => (area.MinX + column * (i + 0.5), y)).ToList();
    }

    /// <summary>
    /// Whether a view of size <paramref name="view"/> fits its column; a view that doesn't is still placed
    /// (centered, overlapping) and reported, because rescaling the view is the user's decision.
    /// </summary>
    public static bool Fits(Box titleBlock, int count, Box view)
    {
        Box area = DrawingArea(titleBlock);
        return view.Width <= area.Width / Math.Max(1, count) && view.Height <= area.Height;
    }
}
