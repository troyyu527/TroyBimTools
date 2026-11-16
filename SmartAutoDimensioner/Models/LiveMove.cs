using static SmartAutoDimensioner.Models.PlanGeometry;

namespace SmartAutoDimensioner.Models;

/// <summary>A dimension already in the view: its id, the elements it references and its line (model mm, plan X/Y).</summary>
public sealed record PlacedDimension(long Id, IReadOnlyList<long> RefElements, Pt2 Origin, Pt2 Direction);

/// <summary>
/// Live offset: when the user moves the Offset slider, each of the tool's dimensions moves sideways to where
/// the planner now puts its string. A dimension is matched to the planned string that is parallel to it and
/// references the same elements (a string Revit took without a wall end references a subset), the nearest
/// one when several fit (the two grid strings at opposite ends of the grids reference the same grids).
/// </summary>
public static class LiveMove
{
    private const double AngleToleranceDegrees = 0.5;

    /// <summary>For each matched dimension that is not already there, the move (model mm) that puts it on its string's new line.</summary>
    public static IReadOnlyList<(long Id, Pt2 Move)> Moves(IReadOnlyList<PlacedDimension> placed, IReadOnlyList<DimensionString> planned,
        double minimumMm = 0.01)
    {
        var moves = new List<(long, Pt2)>();
        foreach (PlacedDimension dimension in placed)
        {
            Pt2 across = Normalize(Perp(dimension.Direction));
            DimensionString? match = planned
                .Where(s => Length(Sub(s.LineEnd, s.LineStart)) > 1e-6 && IsParallel(dimension.Direction, Sub(s.LineEnd, s.LineStart), AngleToleranceDegrees))
                .Select(s => (String: s, Fit: Fit(dimension.RefElements, s.Refs.Select(r => r.ElementId).ToList())))
                .Where(x => x.Fit > 0)
                .OrderByDescending(x => x.Fit)
                .ThenBy(x => Math.Abs(Dot(Sub(x.String.LineStart, dimension.Origin), across)))
                .Select(x => x.String)
                .FirstOrDefault();
            if (match is null)
            {
                continue;
            }

            double distance = Dot(Sub(match.LineStart, dimension.Origin), across);
            if (Math.Abs(distance) >= minimumMm)
            {
                moves.Add((dimension.Id, Scale(across, distance)));
            }
        }

        return moves;
    }

    /// <summary>2 = the same elements, 1 = the dimension's elements are all in the string, 0 = no match.</summary>
    private static int Fit(IReadOnlyList<long> dimension, IReadOnlyList<long> planned)
    {
        var left = planned.GroupBy(id => id).ToDictionary(g => g.Key, g => g.Count());
        foreach (long id in dimension)
        {
            if (!left.TryGetValue(id, out int n) || n == 0)
            {
                return 0;
            }

            left[id] = n - 1;
        }

        return dimension.Count == planned.Count ? 2 : 1;
    }
}
