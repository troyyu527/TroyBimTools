namespace SmartAutoDimensioner.Models;

/// <summary>Pure 2D plan math in millimetres: vectors, projection, grouping by direction, merging along a line.</summary>
public static class PlanGeometry
{
    public static Pt2 Add(Pt2 a, Pt2 b) => new(a.X + b.X, a.Y + b.Y);

    public static Pt2 Sub(Pt2 a, Pt2 b) => new(a.X - b.X, a.Y - b.Y);

    public static Pt2 Scale(Pt2 a, double s) => new(a.X * s, a.Y * s);

    public static double Dot(Pt2 a, Pt2 b) => a.X * b.X + a.Y * b.Y;

    public static double Length(Pt2 a) => Math.Sqrt(Dot(a, a));

    public static Pt2 Normalize(Pt2 a)
    {
        double length = Length(a);
        return length < 1e-9 ? throw new ArgumentException("Zero-length direction") : Scale(a, 1 / length);
    }

    /// <summary>The direction turned 90° counter-clockwise.</summary>
    public static Pt2 Perp(Pt2 a) => new(-a.Y, a.X);

    /// <summary>
    /// The undirected line angle in degrees, in [0, 180): a direction and its reverse give the same angle.
    /// </summary>
    public static double LineAngle(Pt2 direction)
    {
        double angle = Math.Atan2(direction.Y, direction.X) * 180 / Math.PI;
        angle %= 180;
        if (angle < 0)
        {
            angle += 180;
        }

        return angle >= 180 - 1e-9 ? 0 : angle;
    }

    /// <summary>The unit direction for a line angle, so every group's direction is the same whichever way its lines were drawn.</summary>
    public static Pt2 DirectionOf(double lineAngle) =>
        new(Math.Cos(lineAngle * Math.PI / 180), Math.Sin(lineAngle * Math.PI / 180));

    /// <summary>The smallest difference between two line angles, in degrees (0–90).</summary>
    public static double AngleBetween(double a, double b)
    {
        double diff = Math.Abs(a - b) % 180;
        return Math.Min(diff, 180 - diff);
    }

    /// <summary>True when the direction is parallel or anti-parallel to d within the tolerance.</summary>
    public static bool IsParallel(Pt2 direction, Pt2 d, double toleranceDegrees) =>
        AngleBetween(LineAngle(direction), LineAngle(d)) <= toleranceDegrees;

    /// <summary>
    /// Groups items whose line directions agree within the tolerance (a direction and its reverse are the
    /// same). Each group's angle is its first item's (in angle order); groups are returned by angle.
    /// Lines near 0° and near 180° are one group.
    /// </summary>
    public static IReadOnlyList<(double Angle, IReadOnlyList<T> Items)> GroupByDirection<T>(IEnumerable<T> items, Func<T, Pt2> direction,
        double toleranceDegrees)
    {
        var sorted = items.Select(i => (Angle: LineAngle(direction(i)), Item: i)).OrderBy(x => x.Angle).ToList();
        var groups = new List<(double Angle, List<T> Items)>();
        foreach (var (angle, item) in sorted)
        {
            if (groups.Count > 0 && AngleBetween(groups[^1].Angle, angle) <= toleranceDegrees)
            {
                groups[^1].Items.Add(item);
            }
            else
            {
                groups.Add((angle, new List<T> { item }));
            }
        }

        // 179.9° and 0.1° are the same line direction: the last group joins the first.
        if (groups.Count > 1 && AngleBetween(groups[0].Angle, groups[^1].Angle) <= toleranceDegrees)
        {
            groups[0].Items.InsertRange(0, groups[^1].Items);
            groups.RemoveAt(groups.Count - 1);
        }

        return groups.Select(g => (g.Angle, (IReadOnlyList<T>)g.Items)).ToList();
    }

    /// <summary>
    /// Sorts items by their coordinate along a line and drops any item within the tolerance of the one kept
    /// before it (two references on the same spot would make a zero segment). Returns the kept and the dropped.
    /// </summary>
    public static (IReadOnlyList<(double At, T Item)> Kept, IReadOnlyList<(T Item, T SameAs)> Dropped) SortAndMerge<T>(
        IEnumerable<(double At, T Item)> items, double toleranceMm)
    {
        var kept = new List<(double At, T Item)>();
        var dropped = new List<(T, T)>();
        foreach (var entry in items.OrderBy(x => x.At))
        {
            if (kept.Count > 0 && entry.At - kept[^1].At <= toleranceMm)
            {
                dropped.Add((entry.Item, kept[^1].Item));
            }
            else
            {
                kept.Add(entry);
            }
        }

        return (kept, dropped);
    }

    /// <summary>Consecutive differences of sorted coordinates: the segment values of a string.</summary>
    public static IReadOnlyList<double> Segments(IReadOnlyList<double> sorted) =>
        Enumerable.Range(1, Math.Max(0, sorted.Count - 1)).Select(i => sorted[i] - sorted[i - 1]).ToList();

    /// <summary>Clusters values that lie within the tolerance of the cluster's first value (values sorted first).</summary>
    public static IReadOnlyList<IReadOnlyList<(double At, T Item)>> Cluster<T>(IEnumerable<(double At, T Item)> items, double toleranceMm)
    {
        var clusters = new List<List<(double At, T Item)>>();
        foreach (var entry in items.OrderBy(x => x.At))
        {
            if (clusters.Count > 0 && entry.At - clusters[^1][0].At <= toleranceMm)
            {
                clusters[^1].Add(entry);
            }
            else
            {
                clusters.Add(new List<(double At, T Item)> { entry });
            }
        }

        return clusters;
    }
}
