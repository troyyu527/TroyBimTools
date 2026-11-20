using RevitBimAiAgent.Protocol;

namespace RevitBimAiAgent.Models;

/// <summary>One line of the preview, in millimetres (X, Y, Z in Revit's internal coordinates). New elements and changed ones are drawn in different colors.</summary>
public sealed record PreviewLine(double[] FromMm, double[] ToMm, bool IsNew);

/// <summary>
/// What the view draws while a plan waits (F13), as lines: a box for each new column (at its grid point, from base
/// to top level), a box along each new wall's footprint, a rectangle at each new level's height over the grids'
/// extent, and the bounding box of each element the plan changes. Pure; Revit draws the lines.
/// </summary>
public static class PlanPreviewGeometry
{
    /// <summary>The square drawn for a column (its type's real size isn't known to the plan).</summary>
    public const double ColumnMm = 400;

    /// <summary>The width drawn for a wall's footprint.</summary>
    public const double WallMm = 200;

    /// <param name="levelZ">A level's height in internal coordinates (mm), by id.</param>
    /// <param name="elevationZ">A level elevation as the user gave it (relative to the project base) → internal height (mm).</param>
    /// <param name="changedBoxes">The bounding boxes (min, max in mm) of the existing elements the plan changes.</param>
    /// <param name="grids">For a new level's extent.</param>
    public static IReadOnlyList<PreviewLine> Lines(ChangePlan plan, Func<long, double> levelZ, Func<double, double> elevationZ,
        IReadOnlyList<(double[] Min, double[] Max)> changedBoxes, IReadOnlyList<GridInfo> grids)
    {
        var lines = new List<PreviewLine>();
        foreach (PlanItem item in plan.Items)
        {
            switch (item.Action)
            {
                case PlanActions.CreateColumn:
                {
                    double x = item.StartMm![0], y = item.StartMm[1], h = ColumnMm / 2;
                    Prism(lines, [(x - h, y - h), (x + h, y - h), (x + h, y + h), (x - h, y + h)],
                        levelZ(item.LevelId!.Value), levelZ(item.TopLevelId!.Value), true);
                    break;
                }

                case PlanActions.CreateWall:
                {
                    double ax = item.StartMm![0], ay = item.StartMm[1], bx = item.EndMm![0], by = item.EndMm[1];
                    double length = Math.Sqrt((bx - ax) * (bx - ax) + (by - ay) * (by - ay));
                    double nx = -(by - ay) / length * WallMm / 2, ny = (bx - ax) / length * WallMm / 2;
                    double bottom = levelZ(item.LevelId!.Value);
                    double top = item.TopLevelId is { } topId ? levelZ(topId) : bottom + item.HeightMm!.Value;
                    Prism(lines, [(ax + nx, ay + ny), (bx + nx, by + ny), (bx - nx, by - ny), (ax - nx, ay - ny)], bottom, top, true);
                    break;
                }

                case PlanActions.CreateLevel:
                {
                    (double minX, double minY, double maxX, double maxY) = Extent(grids);
                    double z = elevationZ(item.ElevationMm!.Value);
                    Loop(lines, [(minX, minY), (maxX, minY), (maxX, maxY), (minX, maxY)], z, true);
                    break;
                }
            }
        }

        foreach ((double[] min, double[] max) in changedBoxes)
        {
            Prism(lines, [(min[0], min[1]), (max[0], min[1]), (max[0], max[1]), (min[0], max[1])], min[2], max[2], false);
        }

        return lines;
    }

    /// <summary>The grids' extent, or 10 m around the origin when there are none.</summary>
    private static (double MinX, double MinY, double MaxX, double MaxY) Extent(IReadOnlyList<GridInfo> grids)
    {
        if (grids.Count == 0)
        {
            return (-5000, -5000, 5000, 5000);
        }

        IEnumerable<double[]> points = grids.SelectMany(g => new[] { g.StartMm, g.EndMm }).ToList();
        return (points.Min(p => p[0]), points.Min(p => p[1]), points.Max(p => p[0]), points.Max(p => p[1]));
    }

    /// <summary>A closed outline at <paramref name="bottom"/> and at <paramref name="top"/>, joined at the corners.</summary>
    private static void Prism(List<PreviewLine> lines, (double X, double Y)[] corners, double bottom, double top, bool isNew)
    {
        Loop(lines, corners, bottom, isNew);
        Loop(lines, corners, top, isNew);
        foreach ((double x, double y) in corners)
        {
            lines.Add(new PreviewLine([x, y, bottom], [x, y, top], isNew));
        }
    }

    private static void Loop(List<PreviewLine> lines, (double X, double Y)[] corners, double z, bool isNew)
    {
        for (int i = 0; i < corners.Length; i++)
        {
            (double ax, double ay) = corners[i];
            (double bx, double by) = corners[(i + 1) % corners.Length];
            lines.Add(new PreviewLine([ax, ay, z], [bx, by, z], isNew));
        }
    }
}
