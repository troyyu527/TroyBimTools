using System.Text.RegularExpressions;

namespace RevitBimAiAgent.Protocol;

/// <summary>A grid intersection: its name as the user would say it ("C-3") and its plan point in millimetres.</summary>
public sealed record GridPoint(string Name, double XMm, double YMm);

/// <summary>The intersections a request names, and anything the user should know about how it was read.</summary>
public sealed record GridPoints(IReadOnlyList<GridPoint> Points, IReadOnlyList<string> Notes);

/// <summary>
/// Turns what a user calls grid intersections into plan points (pure, so it is tested with the snapshot grids):
/// <list type="bullet">
/// <item>one intersection: "C-3", "C/3", "C3", "C x 3";</item>
/// <item>a range along one grid: "C-3 to C-6" (every numbered grid crossing C from 3 to 6);</item>
/// <item>a block: "A-1 to C-3" (every lettered grid from A to C × every numbered grid from 1 to 3);</item>
/// <item>every intersection of one grid: "grid C", "all intersections of grid C";</item>
/// <item>several of these separated by commas, ";" or "and".</item>
/// </list>
/// Ranges keep to the grids named like their ends: numbers (3, 3.5) with numbers, letters (C, B.1) with
/// letters, so reference grids such as "Block 37 Left" in between are left out (and named in a note).
/// Unknown, curved or parallel grids are an <see cref="InvalidOperationException"/> whose message says why.
/// </summary>
public static class GridMath
{
    /// <summary>Two grids cross only within their drawn extents, give or take this much.</summary>
    private const double ToleranceMm = 10;

    private static readonly Regex Separators = new(@"\s*(?:,|;|\band\b)\s*", RegexOptions.IgnoreCase);
    private static readonly Regex RangeWord = new(@"\s+(?:to|through|thru)\s+|\s*\.\.\s*", RegexOptions.IgnoreCase);
    private static readonly Regex WholeGrid = new(
        @"^(?:all\s+(?:the\s+)?(?:intersections|points)\s+(?:of|on|along)\s+(?:grid(?:\s+line)?\s+)?|grid(?:\s+line)?\s+)(.+)$", RegexOptions.IgnoreCase);

    public static GridPoints Resolve(string spec, IReadOnlyList<GridInfo> grids)
    {
        if (string.IsNullOrWhiteSpace(spec))
        {
            throw new InvalidOperationException("No grid intersection was given; say e.g. \"C-3\" or \"C-3 to C-6\".");
        }

        var points = new List<GridPoint>();
        var notes = new List<string>();
        foreach (string part in Separators.Split(spec.Trim()).Where(p => p.Length > 0))
        {
            Match whole = WholeGrid.Match(part);
            if (whole.Success)
            {
                AddAll(points, notes, AllOf(Find(whole.Groups[1].Value, grids), grids));
                continue;
            }

            string[] ends = RangeWord.Split(part);
            if (ends.Length == 2)
            {
                AddAll(points, notes, Range(Pair(ends[0], grids), Pair(ends[1], grids), grids));
            }
            else if (ends.Length == 1)
            {
                (GridInfo a, GridInfo b) = Pair(part, grids);
                points.Add(Point(a, b));
            }
            else
            {
                throw new InvalidOperationException($"\"{part}\" has more than two ends; a range is e.g. \"C-3 to C-6\".");
            }
        }

        // The same point named twice ("C-3, C-3 to C-6") is one point
        var distinct = new List<GridPoint>();
        foreach (GridPoint p in points)
        {
            if (!distinct.Any(d => Math.Abs(d.XMm - p.XMm) < 1 && Math.Abs(d.YMm - p.YMm) < 1))
            {
                distinct.Add(p);
            }
        }

        return new GridPoints(distinct, notes.Distinct().ToList());
    }

    /// <summary>
    /// Straight runs from intersection to intersection, for walls: "A-1 to A-4" is one run, "A-1 to A-4 to C-4" two,
    /// and parts separated by commas, ";" or "and" are separate runs.
    /// </summary>
    public static IReadOnlyList<(GridPoint From, GridPoint To)> Runs(string spec, IReadOnlyList<GridInfo> grids)
    {
        if (string.IsNullOrWhiteSpace(spec))
        {
            throw new InvalidOperationException("No wall run was given; say e.g. \"A-1 to A-4\".");
        }

        var runs = new List<(GridPoint, GridPoint)>();
        foreach (string part in Separators.Split(spec.Trim()).Where(p => p.Length > 0))
        {
            string[] ends = RangeWord.Split(part);
            if (ends.Length < 2)
            {
                throw new InvalidOperationException($"\"{part}\" is one point; a wall runs from one intersection to another, e.g. \"A-1 to A-4\".");
            }

            GridPoint[] points = ends.Select(end => { (GridInfo a, GridInfo b) = Pair(end, grids); return Point(a, b); }).ToArray();
            for (int i = 1; i < points.Length; i++)
            {
                if (Math.Abs(points[i].XMm - points[i - 1].XMm) < 1 && Math.Abs(points[i].YMm - points[i - 1].YMm) < 1)
                {
                    throw new InvalidOperationException($"{points[i - 1].Name} and {points[i].Name} are the same point; a wall needs two.");
                }

                runs.Add((points[i - 1], points[i]));
            }
        }

        return runs;
    }

    /// <summary>The grid named <paramref name="name"/> (any case, spaces trimmed); unknown → an error with the names that come close.</summary>
    public static GridInfo Find(string name, IReadOnlyList<GridInfo> grids)
    {
        string wanted = name.Trim();
        GridInfo? hit = grids.FirstOrDefault(g => string.Equals(g.Name, wanted, StringComparison.OrdinalIgnoreCase));
        if (hit is not null)
        {
            return hit.Curved ? throw new InvalidOperationException($"Grid {hit.Name} is curved; only straight grids can be used.") : hit;
        }

        string[] near = grids.Select(g => g.Name)
            .Where(n => n.Contains(wanted, StringComparison.OrdinalIgnoreCase) || Distance(n.ToLowerInvariant(), wanted.ToLowerInvariant()) <= 1)
            .Order(Naming.Natural).Take(8).ToArray();
        throw new InvalidOperationException(
            $"There is no grid \"{wanted}\"." + (near.Length > 0 ? $" Did you mean {string.Join(", ", near)}?" : " list_grids shows the grids."));
    }

    /// <summary>
    /// The level named <paramref name="name"/> (any case; "level 2" also finds "Level 2", "L2" finds "Level 2" when no
    /// level is called L2); unknown → an error with the names that come close.
    /// </summary>
    public static LevelInfo FindLevel(string name, IReadOnlyList<LevelInfo> levels)
    {
        string wanted = string.Join(' ', name.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries));
        LevelInfo? hit = levels.FirstOrDefault(l => string.Equals(l.Name, wanted, StringComparison.OrdinalIgnoreCase));
        if (hit is not null)
        {
            return hit;
        }

        // "L2" ↔ "Level 2"
        Match shortName = Regex.Match(wanted, @"^(?:L|Level\s*)(\d+)$", RegexOptions.IgnoreCase);
        if (shortName.Success)
        {
            string number = shortName.Groups[1].Value;
            LevelInfo[] same = levels.Where(l => Regex.IsMatch(l.Name, $@"^(?:L|Level\s*){number}$", RegexOptions.IgnoreCase)).ToArray();
            if (same.Length == 1)
            {
                return same[0];
            }
        }

        // "5th floor", "fifth floor", "floor 5" ↔ "Fifth Level" (in Revit: the user's "5th floor to the roof" found no level
        // and the model gave up without a word)
        if (StoreyNumber(wanted) is int storey)
        {
            LevelInfo[] same = levels.Where(l => StoreyNumber(l.Name) == storey).ToArray();
            if (same.Length == 1)
            {
                return same[0];
            }
        }

        string[] near = levels.Select(l => l.Name)
            .Where(n => n.Contains(wanted, StringComparison.OrdinalIgnoreCase) || Distance(n.ToLowerInvariant(), wanted.ToLowerInvariant()) <= 1)
            .Take(8).ToArray();
        string[] all = levels.OrderBy(l => l.ElevationMm).Select(l => l.Name).ToArray();
        throw new InvalidOperationException($"There is no level \"{wanted}\"." + (
            near.Length > 0 ? $" Did you mean {string.Join(", ", near)}?"
            : all.Length <= 40 ? $" The levels are: {string.Join(", ", all)}."
            : " list_levels shows the levels."));
    }

    private static readonly string[] Ordinals =
        ["first", "second", "third", "fourth", "fifth", "sixth", "seventh", "eighth", "ninth", "tenth",
         "eleventh", "twelfth", "thirteenth", "fourteenth", "fifteenth", "sixteenth", "seventeenth", "eighteenth", "nineteenth", "twentieth"];

    /// <summary>
    /// The storey a level name or a user's words give: "5th floor", "Fifth Level", "Level 5", "floor 5", "L5" → 5; null
    /// without a floor/level word or with more than one number ("L1 - Block 43").
    /// </summary>
    public static int? StoreyNumber(string text)
    {
        string t = text.Trim().ToLowerInvariant();
        bool storeyWord = Regex.IsMatch(t, @"\b(floor|level|storey|story)\b") || Regex.IsMatch(t, @"^l\d+$");
        if (!storeyWord)
        {
            return null;
        }

        List<int> numbers = Regex.Matches(t, @"\d+").Select(m => int.Parse(m.Value)).ToList();
        numbers.AddRange(Regex.Matches(t, @"[a-z]+").Select(m => Array.IndexOf(Ordinals, m.Value)).Where(i => i >= 0).Select(i => i + 1));
        return numbers.Count == 1 ? numbers[0] : null;
    }

    /// <summary>One intersection named as two grids: "C-3", "C/3", "C x 3", "C3".</summary>
    private static (GridInfo, GridInfo) Pair(string text, IReadOnlyList<GridInfo> grids)
    {
        string t = text.Trim();
        var names = new HashSet<string>(grids.Select(g => g.Name), StringComparer.OrdinalIgnoreCase);

        // Split at a separator where both sides are grid names (names may contain "-" or spaces themselves)
        foreach (Match m in Regex.Matches(t, @"\s*(?:-|/|\\|\s[x×]\s|×)\s*"))
        {
            string left = t[..m.Index].Trim(), right = t[(m.Index + m.Length)..].Trim();
            if (names.Contains(left) && names.Contains(right))
            {
                return Crossing(Find(left, grids), Find(right, grids));
            }
        }

        // "C3": a letter part and a number part
        Match glued = Regex.Match(t, @"^([A-Za-z]{1,2}(?:\.\d+)?)(\d+(?:\.\d+)?)$");
        if (glued.Success && names.Contains(glued.Groups[1].Value) && names.Contains(glued.Groups[2].Value))
        {
            return Crossing(Find(glued.Groups[1].Value, grids), Find(glued.Groups[2].Value, grids));
        }

        // Name the side that isn't a grid
        Match first = Regex.Match(t, @"\s*(?:-|/|\s[x×]\s|×)\s*");
        if (first.Success)
        {
            Find(t[..first.Index], grids);
            Find(t[(first.Index + first.Length)..], grids);
        }

        throw new InvalidOperationException($"\"{t}\" isn't an intersection of two grids; say e.g. \"C-3\".");
    }

    private static (GridInfo, GridInfo) Crossing(GridInfo a, GridInfo b)
    {
        if (a.Id == b.Id)
        {
            throw new InvalidOperationException($"\"{a.Name}-{b.Name}\" names grid {a.Name} twice; an intersection needs two grids.");
        }

        return (a, b);
    }

    private static GridPoint Point(GridInfo a, GridInfo b) =>
        Intersect(a, b) is { } p ? new GridPoint($"{a.Name}-{b.Name}", p.X, p.Y)
        : throw new InvalidOperationException(Parallel(a, b)
            ? $"Grids {a.Name} and {b.Name} are parallel; they have no intersection."
            : $"Grids {a.Name} and {b.Name} don't meet within their drawn length.");

    /// <summary>
    /// From one intersection to another. The first grids of both ends form one axis, the second grids the other;
    /// each axis holds its two grids and the grids named like them that lie between, measured where they cross
    /// the other axis' first grid. "C-3 to C-6" is the axis {C} × {3, 4, 5, 6}.
    /// </summary>
    private static IEnumerable<(GridPoint? Point, string? Note)> Range((GridInfo, GridInfo) from, (GridInfo, GridInfo) to, IReadOnlyList<GridInfo> grids)
    {
        (GridInfo a1, GridInfo b1) = from;
        (GridInfo a2, GridInfo b2) = to;

        // "3-C to C-6": line the ends up by the grid they share
        if (a1.Id != a2.Id && b1.Id != b2.Id && (a1.Id == b2.Id || b1.Id == a2.Id))
        {
            (a2, b2) = (b2, a2);
        }

        (List<GridInfo> axisA, List<string> leftOutA) = Between(a1, a2, b1, grids);
        (List<GridInfo> axisB, List<string> leftOutB) = Between(b1, b2, a1, grids);
        string? note = leftOutA.Concat(leftOutB).Distinct().ToList() is { Count: > 0 } left
            ? $"Left out grids named unlike the range's ends: {string.Join(", ", left.Order(Naming.Natural))}."
            : null;

        foreach (GridInfo a in axisA)
        {
            foreach (GridInfo b in axisB)
            {
                if (Intersect(a, b) is { } p)
                {
                    yield return (new GridPoint($"{a.Name}-{b.Name}", p.X, p.Y), note);
                }
                else if (a.Id == a1.Id && b.Id == b1.Id || a.Id == a2.Id && b.Id == b2.Id)
                {
                    Point(a, b); // an end that doesn't exist: throws why
                }
                else
                {
                    yield return (null, $"Grids {a.Name} and {b.Name} don't meet, so {a.Name}-{b.Name} is left out.");
                }
            }
        }
    }

    /// <summary>
    /// <paramref name="from"/>, <paramref name="to"/> and the grids between them, ordered from one to the other.
    /// Position = where a grid crosses <paramref name="across"/>; candidates are named like the ends.
    /// </summary>
    private static (List<GridInfo> Grids, List<string> LeftOut) Between(GridInfo from, GridInfo to, GridInfo across, IReadOnlyList<GridInfo> grids)
    {
        if (from.Id == to.Id)
        {
            return ([from], []);
        }

        double? start = Along(across, from), end = Along(across, to);
        if (start is null || end is null)
        {
            GridInfo missing = start is null ? from : to;
            throw new InvalidOperationException($"Grid {missing.Name} doesn't cross grid {across.Name}, so the range can't be measured along it.");
        }

        double lo = Math.Min(start.Value, end.Value) - ToleranceMm, hi = Math.Max(start.Value, end.Value) + ToleranceMm;
        Kind kind = KindOf(from.Name) == KindOf(to.Name) ? KindOf(from.Name) : Kind.Other;
        var inside = new List<(GridInfo Grid, double At)>();
        var leftOut = new List<string>();
        foreach (GridInfo g in grids.Where(g => !g.Curved && g.Id != across.Id))
        {
            if (Along(across, g) is not { } at || at < lo || at > hi)
            {
                continue;
            }

            if (g.Id == from.Id || g.Id == to.Id || (kind != Kind.Other && KindOf(g.Name) == kind))
            {
                inside.Add((g, at));
            }
            else
            {
                leftOut.Add(g.Name);
            }
        }

        bool ascending = end > start;
        return (inside.OrderBy(x => ascending ? x.At : -x.At).Select(x => x.Grid).ToList(), leftOut);
    }

    /// <summary>Every intersection along one grid with the numbered or lettered grids; reference grids are named in a note.</summary>
    private static IEnumerable<(GridPoint? Point, string? Note)> AllOf(GridInfo grid, IReadOnlyList<GridInfo> grids)
    {
        var crossings = grids.Where(g => !g.Curved && g.Id != grid.Id)
            .Select(g => (Grid: g, At: Along(grid, g)))
            .Where(x => x.At is not null)
            .OrderBy(x => x.At)
            .ToList();
        List<string> reference = crossings.Where(x => KindOf(x.Grid.Name) == Kind.Other).Select(x => x.Grid.Name).ToList();
        string? note = reference.Count > 0 ? $"Left out reference grids crossing {grid.Name}: {string.Join(", ", reference)}." : null;
        var kept = crossings.Where(x => KindOf(x.Grid.Name) != Kind.Other).ToList();
        if (kept.Count == 0)
        {
            throw new InvalidOperationException($"No numbered or lettered grid crosses grid {grid.Name}.");
        }

        foreach ((GridInfo other, _) in kept)
        {
            yield return (Point(grid, other), note);
        }
    }

    private static void AddAll(List<GridPoint> points, List<string> notes, IEnumerable<(GridPoint? Point, string? Note)> found)
    {
        foreach ((GridPoint? point, string? note) in found)
        {
            if (point is not null)
            {
                points.Add(point);
            }

            if (note is not null)
            {
                notes.Add(note);
            }
        }
    }

    private enum Kind { Number, Letter, Other }

    private static Kind KindOf(string name) =>
        Regex.IsMatch(name, @"^\d+(?:\.\d+)?$") ? Kind.Number
        : Regex.IsMatch(name, @"^[A-Za-z]{1,2}(?:\.\d+)?$") ? Kind.Letter
        : Kind.Other;

    /// <summary>Where <paramref name="other"/> crosses <paramref name="grid"/>, in millimetres from its start; null when they don't meet.</summary>
    private static double? Along(GridInfo grid, GridInfo other)
    {
        if (Intersect(grid, other) is not { } p)
        {
            return null;
        }

        return Math.Sqrt(Square(p.X - grid.StartMm[0]) + Square(p.Y - grid.StartMm[1]));
    }

    /// <summary>The point where two straight grids meet within their extents (± tolerance), or null.</summary>
    private static (double X, double Y)? Intersect(GridInfo a, GridInfo b)
    {
        double ax = a.StartMm[0], ay = a.StartMm[1], adx = a.EndMm[0] - ax, ady = a.EndMm[1] - ay;
        double bx = b.StartMm[0], by = b.StartMm[1], bdx = b.EndMm[0] - bx, bdy = b.EndMm[1] - by;
        double denominator = adx * bdy - ady * bdx;
        double lengthA = Math.Sqrt(adx * adx + ady * ady), lengthB = Math.Sqrt(bdx * bdx + bdy * bdy);
        if (lengthA == 0 || lengthB == 0 || Math.Abs(denominator) < 1e-9 * lengthA * lengthB)
        {
            return null;
        }

        double t = ((bx - ax) * bdy - (by - ay) * bdx) / denominator;
        double u = ((bx - ax) * ady - (by - ay) * adx) / denominator;
        if (t * lengthA < -ToleranceMm || (t - 1) * lengthA > ToleranceMm || u * lengthB < -ToleranceMm || (u - 1) * lengthB > ToleranceMm)
        {
            return null;
        }

        return (Math.Round(ax + t * adx, 1), Math.Round(ay + t * ady, 1));
    }

    private static bool Parallel(GridInfo a, GridInfo b)
    {
        double adx = a.EndMm[0] - a.StartMm[0], ady = a.EndMm[1] - a.StartMm[1];
        double bdx = b.EndMm[0] - b.StartMm[0], bdy = b.EndMm[1] - b.StartMm[1];
        return Math.Abs(adx * bdy - ady * bdx) < 1e-9 * Math.Sqrt((adx * adx + ady * ady) * (bdx * bdx + bdy * bdy));
    }

    private static double Square(double v) => v * v;

    /// <summary>Edit distance, for "did you mean".</summary>
    private static int Distance(string a, string b)
    {
        var row = Enumerable.Range(0, b.Length + 1).ToArray();
        for (int i = 1; i <= a.Length; i++)
        {
            int previous = row[0];
            row[0] = i;
            for (int j = 1; j <= b.Length; j++)
            {
                int current = row[j];
                row[j] = Math.Min(Math.Min(row[j] + 1, row[j - 1] + 1), previous + (a[i - 1] == b[j - 1] ? 0 : 1));
                previous = current;
            }
        }

        return row[b.Length];
    }
}
