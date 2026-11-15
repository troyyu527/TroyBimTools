using static SmartAutoDimensioner.Models.PlanGeometry;

namespace SmartAutoDimensioner.Models;

/// <summary>
/// Plans the dimension strings for one plan view from plain facts (pure, no Revit): grid bays and overall
/// strings on both sides (F3), column rows to their nearest grids (F4), and openings along their walls (F5).
/// Every element left out is reported with the reason (F7).
/// </summary>
public static class StringPlanner
{
    /// <summary>
    /// All strings for the ticked targets. With picked elements (pick mode, F11) only those are dimensioned:
    /// the picked grids; the picked columns (to any grid); the doors and windows that were picked or sit in a
    /// picked wall.
    /// </summary>
    public static PlanResult Plan(PlanSnapshot snapshot, DimensionTargets targets, DimensionOptions options, IReadOnlyCollection<long>? picked = null)
    {
        bool all = picked is null || picked.Count == 0;
        var pick = all ? new HashSet<long>() : picked!.ToHashSet();
        bool Picked(long id) => all || pick.Contains(id);
        bool OpeningPicked(InstanceInfo o) => all || pick.Contains(o.Id) || (o.HostId is { } host && pick.Contains(host));

        PlanResult result = PlanResult.Empty;
        var grids = snapshot.Grids.Where(g => Picked(g.Id)).ToList();
        if (targets.Grids && grids.Count > 0)
        {
            result = result.Concat(PlanGrids(grids, options));
        }

        var columns = snapshot.Columns.Where(c => Picked(c.Id)).ToList();
        if (targets.Columns && columns.Count > 0)
        {
            result = result.Concat(PlanColumns(columns, snapshot.Grids, options));
        }

        var openings = (targets.Doors ? snapshot.Doors : Array.Empty<InstanceInfo>())
            .Concat(targets.Windows ? snapshot.Windows : Array.Empty<InstanceInfo>()).Where(OpeningPicked).ToList();
        if (openings.Count > 0)
        {
            result = result.Concat(PlanOpenings(snapshot.Walls, openings, options));
        }

        return result;
    }

    /// <summary>
    /// F3: per grid direction, a bay string and an overall string near each end of the grids. The strings sit
    /// inside the grids' common extent: the overall string one offset in from the ends, the bays one more
    /// offset in. With only two grids the bay string would repeat the overall one, so only the overall is made.
    /// </summary>
    public static PlanResult PlanGrids(IReadOnlyList<GridInfo> grids, DimensionOptions options)
    {
        var strings = new List<DimensionString>();
        var skipped = new List<SkippedItem>();
        foreach (GridGroup group in GroupGrids(grids, options, skipped))
        {
            if (group.Grids.Count < 2)
            {
                skipped.AddRange(group.Grids.Select(g => new SkippedItem(g.Grid.Id, "Grid " + g.Grid.Name, "only grid in its direction")));
                continue;
            }

            double offset = options.ModelOffset;
            string names = $"Grids {group.Grids[0].Grid.Name}–{group.Grids[^1].Grid.Name}";
            foreach (var (side, overallAt, baysAt) in new[]
                     {
                         ("start", group.CommonStart + offset, group.CommonStart + 2 * offset),
                         ("end", group.CommonEnd - offset, group.CommonEnd - 2 * offset),
                     })
            {
                var first = group.Grids[0];
                var last = group.Grids[^1];
                strings.Add(Make(StringKind.GridOverall, $"{names}, overall, {side}", group, overallAt,
                    new[] { (first.At, new RefKey(first.Grid.Id, RefKind.Grid)), (last.At, new RefKey(last.Grid.Id, RefKind.Grid)) }));
                if (group.Grids.Count > 2)
                {
                    strings.Add(Make(StringKind.GridBays, $"{names}, bays, {side}", group, baysAt,
                        group.Grids.Select(g => (g.At, new RefKey(g.Grid.Id, RefKind.Grid))).ToList()));
                }
            }
        }

        return new PlanResult(strings, skipped);
    }

    /// <summary>
    /// F4: columns are grouped into rows across each grid direction. A row with columns off the grid lines
    /// gets one string through those columns' centers and, for each, the nearest grid on either side.
    /// Columns that sit on the grid lines have nothing to dimension and are reported as such.
    /// </summary>
    public static PlanResult PlanColumns(IReadOnlyList<InstanceInfo> columns, IReadOnlyList<GridInfo> grids, DimensionOptions options)
    {
        var strings = new List<DimensionString>();
        var reasons = columns.ToDictionary(c => c.Id, _ => new List<string>());
        var used = new HashSet<long>();
        List<GridGroup> groups = GroupGrids(grids, options, new List<SkippedItem>());
        if (groups.Count == 0)
        {
            return new PlanResult(strings, columns.Select(c => Skip(c, "no straight grids in the view")).ToList());
        }

        foreach (GridGroup group in groups)
        {
            Pt2 across = group.Across;
            var candidates = new List<(double Along, ColumnAt Column)>();
            foreach (InstanceInfo column in columns)
            {
                RefKind? kind = PlaneAcross(column, across, options.AngleToleranceDegrees);
                if (kind is null)
                {
                    reasons[column.Id].Add($"rotated relative to {group.Names}");
                    continue;
                }

                double at = Dot(column.Position, across);
                bool onGrid = group.Grids.Any(g => Math.Abs(g.At - at) <= options.MergeToleranceMm);
                if (onGrid)
                {
                    reasons[column.Id].Add("on a grid line");
                }

                candidates.Add((Dot(column.Position, group.Direction), new ColumnAt(column, kind.Value, at, onGrid)));
            }

            foreach (var row in Cluster(candidates, options.RowToleranceMm))
            {
                var offGrid = row.Where(r => !r.Item.OnGrid).Select(r => r.Item).ToList();
                if (offGrid.Count == 0)
                {
                    continue;
                }

                var refs = new List<(double At, RefKey Ref)>();
                var nearGrids = new HashSet<long>();
                foreach (ColumnAt c in offGrid)
                {
                    refs.Add((c.At, new RefKey(c.Column.Id, c.Kind)));
                    GridAt? below = group.Grids.Where(g => g.At < c.At).Select(g => (GridAt?)g).LastOrDefault();
                    GridAt? above = group.Grids.Where(g => g.At > c.At).Select(g => (GridAt?)g).FirstOrDefault();
                    foreach (GridAt? g in new[] { below, above })
                    {
                        if (g is { } grid && nearGrids.Add(grid.Grid.Id))
                        {
                            refs.Add((grid.At, new RefKey(grid.Grid.Id, RefKind.Grid)));
                        }
                    }
                }

                var (kept, dropped) = SortAndMerge(refs, options.MergeToleranceMm);
                foreach (var (item, sameAs) in dropped)
                {
                    if (reasons.TryGetValue(item.ElementId, out List<string>? list))
                    {
                        list.Add($"same position as element {sameAs.ElementId}");
                    }
                }

                if (kept.Count < 2)
                {
                    continue;
                }

                double rowAlong = row.Average(r => r.At);
                strings.Add(Make(StringKind.ColumnRow, $"Columns to {group.Names}, row at {Math.Round(rowAlong)}",
                    group, rowAlong + options.ModelOffset, kept));
                used.UnionWith(kept.Where(k => k.Item.Kind != RefKind.Grid).Select(k => k.Item.ElementId));
            }
        }

        var skipped = columns.Where(c => !used.Contains(c.Id))
            .Select(c => Skip(c, reasons[c.Id].Contains("on a grid line") ? "on grid lines (nothing to dimension)"
                : reasons[c.Id].FirstOrDefault() ?? "no grid nearby"))
            .ToList();
        return new PlanResult(strings, skipped);
    }

    /// <summary>
    /// F5: per straight wall with hosted doors or windows, one string from the wall's start face through each
    /// opening's center to the wall's end face, on the wall's outer side (away from the middle of all walls),
    /// half the wall width plus the offset from the location line. An end without a face is left out.
    /// </summary>
    public static PlanResult PlanOpenings(IReadOnlyList<WallInfo> walls, IReadOnlyList<InstanceInfo> openings, DimensionOptions options)
    {
        var strings = new List<DimensionString>();
        var skipped = new List<SkippedItem>();
        var wallsById = walls.ToDictionary(w => w.Id);
        Pt2 middle = walls.Count == 0 ? new Pt2(0, 0)
            : new Pt2(walls.Average(w => (w.Start.X + w.End.X) / 2), walls.Average(w => (w.Start.Y + w.End.Y) / 2));

        foreach (var hosted in openings.GroupBy(o => o.HostId))
        {
            if (hosted.Key is not { } hostId || !wallsById.TryGetValue(hostId, out WallInfo? wall))
            {
                skipped.AddRange(hosted.Select(o => Skip(o, "host wall is not a straight wall in this view")));
                continue;
            }

            double length = Length(Sub(wall.End, wall.Start));
            if (length < options.MergeToleranceMm)
            {
                skipped.AddRange(hosted.Select(o => Skip(o, "host wall has no length")));
                continue;
            }

            Pt2 d = Normalize(Sub(wall.End, wall.Start));
            var refs = new List<(double At, RefKey Ref)>();
            if (wall.StartAt is { } startAt)
            {
                refs.Add((startAt, new RefKey(wall.Id, RefKind.WallStart)));
            }

            if (wall.EndAt is { } endAt)
            {
                refs.Add((endAt, new RefKey(wall.Id, RefKind.WallEnd)));
            }

            foreach (InstanceInfo opening in hosted)
            {
                RefKind? kind = PlaneAcross(opening, d, options.AngleToleranceDegrees);
                double at = Dot(Sub(opening.Position, wall.Start), d);
                if (kind is null)
                {
                    skipped.Add(Skip(opening, "not aligned with its wall"));
                }
                else if (at < -options.MergeToleranceMm || at > length + options.MergeToleranceMm)
                {
                    skipped.Add(Skip(opening, "outside its wall's ends"));
                }
                else
                {
                    refs.Add((at, new RefKey(opening.Id, kind.Value)));
                }
            }

            var (kept, dropped) = SortAndMerge(refs, options.MergeToleranceMm);
            var byId = hosted.ToDictionary(o => o.Id);
            foreach (var (item, sameAs) in dropped)
            {
                if (byId.TryGetValue(item.ElementId, out InstanceInfo? o))
                {
                    skipped.Add(Skip(o, sameAs.Kind is RefKind.WallStart or RefKind.WallEnd
                        ? "at the wall's end" : $"same position as element {sameAs.ElementId}"));
                }
            }

            if (kept.Count < 2 || kept.All(k => k.Item.Kind is RefKind.WallStart or RefKind.WallEnd))
            {
                foreach (var k in kept.Where(k => byId.ContainsKey(k.Item.ElementId)))
                {
                    skipped.Add(Skip(byId[k.Item.ElementId], "its wall has no end face to dimension to"));
                }

                continue;
            }

            Pt2 n = Perp(d);
            Pt2 wallMiddle = Scale(Add(wall.Start, wall.End), 0.5);
            double side = Dot(Sub(wallMiddle, middle), n) < -1e-6 ? -1 : 1;
            Pt2 lineOrigin = Add(wall.Start, Scale(n, side * (wall.Width / 2 + options.ModelOffset)));
            strings.Add(new DimensionString(StringKind.Openings, $"Openings in wall {wall.Id} ({wall.TypeName})",
                kept.Select(k => k.Item).ToList(),
                Add(lineOrigin, Scale(d, kept[0].At)), Add(lineOrigin, Scale(d, kept[^1].At)),
                Segments(kept.Select(k => k.At).ToList())));
        }

        return new PlanResult(strings, skipped);
    }

    /// <summary>
    /// The instance's center plane that is perpendicular to the measuring direction: CenterLeftRight when the
    /// hand direction is along it, CenterFrontBack when the facing direction is, otherwise none (rotated).
    /// </summary>
    public static RefKind? PlaneAcross(InstanceInfo instance, Pt2 measure, double toleranceDegrees)
    {
        if (Length(instance.Hand) > 1e-9 && IsParallel(instance.Hand, measure, toleranceDegrees))
        {
            return RefKind.CenterLeftRight;
        }

        if (Length(instance.Facing) > 1e-9 && IsParallel(instance.Facing, measure, toleranceDegrees))
        {
            return RefKind.CenterFrontBack;
        }

        return null;
    }

    /// <summary>A string whose references cross the line at the given coordinates across the group, with the line at "along" the grids.</summary>
    private static DimensionString Make(StringKind kind, string label, GridGroup group, double along, IReadOnlyList<(double At, RefKey Ref)> refs) =>
        new(kind, label, refs.Select(r => r.Ref).ToList(), group.Point(along, refs[0].At), group.Point(along, refs[^1].At),
            Segments(refs.Select(r => r.At).ToList()));

    /// <summary>Straight grids grouped by direction, sorted across the direction, with grids on the same line merged.</summary>
    private static List<GridGroup> GroupGrids(IReadOnlyList<GridInfo> grids, DimensionOptions options, List<SkippedItem> skipped)
    {
        var straight = new List<GridInfo>();
        foreach (GridInfo grid in grids)
        {
            if (grid.IsCurved)
            {
                skipped.Add(new SkippedItem(grid.Id, "Grid " + grid.Name, "curved grid"));
            }
            else if (Length(Sub(grid.End, grid.Start)) < options.MergeToleranceMm)
            {
                skipped.Add(new SkippedItem(grid.Id, "Grid " + grid.Name, "grid has no length"));
            }
            else
            {
                straight.Add(grid);
            }
        }

        var groups = new List<GridGroup>();
        foreach (var (angle, items) in GroupByDirection(straight, g => Sub(g.End, g.Start), options.AngleToleranceDegrees))
        {
            Pt2 d = DirectionOf(angle);
            Pt2 across = Across(d);
            var (kept, dropped) = SortAndMerge(items.Select(g => (Dot(Scale(Add(g.Start, g.End), 0.5), across), g)), options.MergeToleranceMm);
            skipped.AddRange(dropped.Select(x => new SkippedItem(x.Item.Id, "Grid " + x.Item.Name, $"on the same line as grid {x.SameAs.Name}")));
            var sorted = kept.Select(k => new GridAt(k.Item, k.At)).ToList();
            double commonStart = sorted.Max(g => Math.Min(Dot(g.Grid.Start, d), Dot(g.Grid.End, d)));
            double commonEnd = sorted.Min(g => Math.Max(Dot(g.Grid.Start, d), Dot(g.Grid.End, d)));
            groups.Add(new GridGroup(d, across, sorted, commonStart, commonEnd));
        }

        return groups;
    }

    private static SkippedItem Skip(InstanceInfo instance, string reason) => new(instance.Id, $"{instance.Family}: {instance.Type}", reason);

    private readonly record struct GridAt(GridInfo Grid, double At);

    private readonly record struct ColumnAt(InstanceInfo Column, RefKind Kind, double At, bool OnGrid);

    /// <summary>
    /// The measuring direction across lines of direction d: perpendicular to d and pointing right (or up for
    /// horizontal lines), so grids 1, 2, 3 drawn left to right come out in that order.
    /// </summary>
    public static Pt2 Across(Pt2 d)
    {
        Pt2 across = Perp(d);
        return across.X < -1e-9 || (Math.Abs(across.X) <= 1e-9 && across.Y < 0) ? Scale(across, -1) : across;
    }

    /// <summary>Parallel grids: their direction, the measuring direction across them, the grids sorted across it, and the stretch along d that all of them cover.</summary>
    private sealed record GridGroup(Pt2 Direction, Pt2 Across, IReadOnlyList<GridAt> Grids, double CommonStart, double CommonEnd)
    {
        public Pt2 Point(double along, double across) => Add(Scale(Direction, along), Scale(Across, across));

        public string Names => Grids.Count == 1 ? $"grid {Grids[0].Grid.Name}" : $"grids {Grids[0].Grid.Name}–{Grids[^1].Grid.Name}";
    }
}
