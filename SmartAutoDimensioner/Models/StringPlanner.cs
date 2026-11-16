using static SmartAutoDimensioner.Models.PlanGeometry;

namespace SmartAutoDimensioner.Models;

/// <summary>
/// Plans the dimension strings for one plan view from plain facts (pure, no Revit), by one rule (the user's,
/// 2026-11-15) for a Run on the whole view and for picked elements alike: take the elements' centerlines,
/// group the parallel ones, and give each group a string from each centerline to the next (center to
/// center) and one overall string. A Run on the whole view is a pick of every element of the ticked targets.
/// Every element left out is reported with the reason (F7).
/// </summary>
public static class StringPlanner
{
    /// <summary>
    /// The strings for the ticked targets: every visible element of them, or with picked elements (pick mode,
    /// F11) only the picked ones (still only of ticked targets).
    /// </summary>
    public static PlanResult Plan(PlanSnapshot snapshot, DimensionTargets targets, DimensionOptions options, IReadOnlyCollection<long>? picked = null)
    {
        var skipped = new List<SkippedItem>();
        List<CenterLine> lines = CenterLines(snapshot, targets, options, skipped);
        if (picked is { Count: > 0 })
        {
            var pick = picked.ToHashSet();
            lines = lines.Where(l => pick.Contains(l.Id)).ToList();
            skipped = skipped.Where(s => pick.Contains(s.ElementId)).ToList();
        }

        return PlanLines(lines, options, skipped);
    }

    /// <summary>One centerline of an element in plan: where it runs, which reference measures it, and the points the strings must clear.</summary>
    public sealed record CenterLine(long Id, string Name, string What, int Rank, RefKind Kind, Pt2 Point, Pt2 Direction, IReadOnlyList<Pt2> Extent)
    {
        public bool IsGrid => Kind == RefKind.Grid;
    }

    /// <summary>
    /// The centerlines of the ticked targets: a grid's line; a wall's location line; a column's two center
    /// planes; a door's or window's center (left/right) plane; a beam's axis (whichever center plane runs along it).
    /// </summary>
    public static List<CenterLine> CenterLines(PlanSnapshot snapshot, DimensionTargets targets, DimensionOptions options, List<SkippedItem> skipped)
    {
        var lines = new List<CenterLine>();
        if (targets.Grids)
        {
            foreach (GridInfo grid in snapshot.Grids)
            {
                Pt2 d = Sub(grid.End, grid.Start);
                if (grid.IsCurved || Length(d) < options.MergeToleranceMm)
                {
                    skipped.Add(new SkippedItem(grid.Id, "Grid " + grid.Name, grid.IsCurved ? "curved grid" : "grid has no length"));
                    continue;
                }

                lines.Add(new CenterLine(grid.Id, "Grid " + grid.Name, "grid", 0, RefKind.Grid, Scale(Add(grid.Start, grid.End), 0.5), d, new[] { grid.Start, grid.End }));
            }
        }

        if (targets.Walls)
        {
            foreach (WallInfo wall in snapshot.Walls)
            {
                Pt2 d = Sub(wall.End, wall.Start);
                if (Length(d) >= options.MergeToleranceMm)
                {
                    lines.Add(new CenterLine(wall.Id, "Wall " + wall.TypeName, "wall", 1, RefKind.WallCenter, wall.Start, d, new[] { wall.Start, wall.End }));
                }
            }
        }

        if (targets.Columns)
        {
            foreach (InstanceInfo column in snapshot.Columns)
            {
                int before = lines.Count;
                if (Has(column, RefKind.CenterLeftRight) && Length(column.Hand) > 1e-9)
                {
                    lines.Add(Line(column, "column", 2, RefKind.CenterLeftRight, Perp(column.Hand)));
                }

                if (Has(column, RefKind.CenterFrontBack) && Length(column.Facing) > 1e-9)
                {
                    lines.Add(Line(column, "column", 2, RefKind.CenterFrontBack, Perp(column.Facing)));
                }

                if (lines.Count == before)
                {
                    skipped.Add(Skip(column, "its family has no center references"));
                }
            }
        }

        foreach (var (on, openings, what) in new[] { (targets.Doors, snapshot.Doors, "door"), (targets.Windows, snapshot.Windows, "window") })
        {
            foreach (InstanceInfo opening in on ? openings : Array.Empty<InstanceInfo>())
            {
                if (Has(opening, RefKind.CenterLeftRight) && Length(opening.Hand) > 1e-9)
                {
                    lines.Add(Line(opening, what, 4, RefKind.CenterLeftRight, Perp(opening.Hand)));
                }
                else
                {
                    skipped.Add(Skip(opening, "its family has no center (left/right) reference"));
                }
            }
        }

        if (targets.Framing)
        {
            foreach (InstanceInfo beam in snapshot.Framing ?? Array.Empty<InstanceInfo>())
            {
                if (beam.Start is not { } start || beam.End is not { } end || Length(Sub(end, start)) < options.MergeToleranceMm)
                {
                    skipped.Add(Skip(beam, "not a straight beam in this view"));
                    continue;
                }

                Pt2 axis = Sub(end, start);
                RefKind? kind = Has(beam, RefKind.CenterFrontBack) && IsAcross(beam.Facing, axis, options) ? RefKind.CenterFrontBack
                    : Has(beam, RefKind.CenterLeftRight) && IsAcross(beam.Hand, axis, options) ? RefKind.CenterLeftRight
                    : null;
                if (kind is null)
                {
                    skipped.Add(Skip(beam, "its family has no center reference along its axis"));
                    continue;
                }

                lines.Add(new CenterLine(beam.Id, $"{beam.Family}: {beam.Type}", "beam", 3, kind.Value, beam.Position, axis, new[] { start, end }));
            }
        }

        return lines;
    }

    /// <summary>
    /// The strings for a set of centerlines: grouped by direction (a direction and its reverse are one); in
    /// each group the centerlines are sorted across the direction, those on the same line merged (a grid is
    /// kept over a wall, a wall over a column, and so on); three or more positions give a center-to-center
    /// string, two or more an overall string. The strings run beside the elements, the center-to-center one
    /// nearer: above lines that run up and down, left of lines that run across. With only grids they sit
    /// inside the grids' ends, clear of the bubbles.
    /// </summary>
    public static PlanResult PlanLines(IReadOnlyList<CenterLine> lines, DimensionOptions options, IReadOnlyList<SkippedItem> skippedBefore)
    {
        var strings = new List<DimensionString>();
        var used = new HashSet<long>();
        foreach (var (angle, group) in GroupByDirection(lines, l => l.Direction, options.AngleToleranceDegrees))
        {
            Pt2 d = DirectionOf(angle);
            Pt2 across = Across(d);
            Pt2 side = angle >= 45 ? d : Scale(d, -1);

            var positions = Cluster(group.Select(l => (Dot(l.Point, across), l)), options.MergeToleranceMm)
                .Select(c => c.OrderBy(x => x.Item.Rank).First())
                .ToList();
            if (positions.Count < 2)
            {
                continue;
            }

            double nearAt, farAt;
            var others = group.Where(l => !l.IsGrid).ToList();
            if (others.Count > 0)
            {
                double edge = others.SelectMany(l => l.Extent).Max(p => Dot(p, side));
                (nearAt, farAt) = (edge + options.ModelOffset, edge + 2 * options.ModelOffset);
            }
            else
            {
                double gridEnd = group.Min(l => l.Extent.Max(p => Dot(p, side)));
                (nearAt, farAt) = (gridEnd - 2 * options.ModelOffset, gridEnd - options.ModelOffset);
            }

            string name = Describe(angle, group);
            var refs = positions.Select(p => (p.At, new RefKey(p.Item.Id, p.Item.Kind))).ToList();
            if (positions.Count > 2)
            {
                strings.Add(Make(StringKind.CenterToCenter, name + ": center to center", side, across, nearAt, refs));
            }

            strings.Add(Make(StringKind.Overall, name + ": overall", side, across, positions.Count > 2 ? farAt : nearAt, new[] { refs[0], refs[^1] }));
            used.UnionWith(group.Select(l => l.Id));
        }

        var skipped = skippedBefore.ToList();
        var reported = skipped.Select(s => s.ElementId).ToHashSet();
        foreach (CenterLine line in lines.Where(l => !used.Contains(l.Id)))
        {
            if (reported.Add(line.Id))
            {
                skipped.Add(new SkippedItem(line.Id, line.Name, "no other parallel centerline to dimension to"));
            }
        }

        return new PlanResult(strings, skipped);
    }

    /// <summary>"Vertical centerlines (3 grids, 2 columns)", "Centerlines at 30° (2 grids)".</summary>
    private static string Describe(double angle, IReadOnlyList<CenterLine> group)
    {
        string direction = Math.Abs(angle - 90) <= 0.5 ? "Vertical centerlines" : angle <= 0.5 || angle >= 179.5 ? "Horizontal centerlines" : $"Centerlines at {angle:0.#}°";
        string what = string.Join(", ", group.GroupBy(l => l.What).OrderBy(g => g.Min(l => l.Rank))
            .Select(g => (Count: g.Select(l => l.Id).Distinct().Count(), g.Key))
            .Select(x => $"{x.Count} {x.Key}{(x.Count == 1 ? "" : "s")}"));
        return $"{direction} ({what})";
    }

    private static DimensionString Make(StringKind kind, string label, Pt2 side, Pt2 across, double at, IReadOnlyList<(double At, RefKey Ref)> refs)
    {
        Pt2 Point(double a) => Add(Scale(side, at), Scale(across, a));
        return new DimensionString(kind, label, refs.Select(r => r.Ref).ToList(), Point(refs[0].At), Point(refs[^1].At),
            Segments(refs.Select(r => r.At).ToList()));
    }

    private static CenterLine Line(InstanceInfo instance, string what, int rank, RefKind kind, Pt2 direction) =>
        new(instance.Id, $"{instance.Family}: {instance.Type}", what, rank, kind, instance.Position, direction, new[] { instance.Position });

    private static bool Has(InstanceInfo instance, RefKind kind) => instance.References.TryGetValue(kind.ToString(), out int n) && n > 0;

    private static bool IsAcross(Pt2 normal, Pt2 axis, DimensionOptions options) =>
        Length(normal) > 1e-9 && IsParallel(Perp(normal), axis, options.AngleToleranceDegrees);

    private static SkippedItem Skip(InstanceInfo instance, string reason) => new(instance.Id, $"{instance.Family}: {instance.Type}", reason);

    /// <summary>
    /// The measuring direction across lines of direction d: perpendicular to d and pointing right (or up for
    /// horizontal lines), so grids 1, 2, 3 drawn left to right come out in that order.
    /// </summary>
    public static Pt2 Across(Pt2 d)
    {
        Pt2 across = Perp(d);
        return across.X < -1e-9 || (Math.Abs(across.X) <= 1e-9 && across.Y < 0) ? Scale(across, -1) : across;
    }
}
