namespace SmartAutoDimensioner.Models;

/// <summary>
/// The lines the preview draws for planned strings (F10), in model mm: each string's dimension line, a
/// witness line across it at every reference and a 45° tick at every reference, sized in paper mm × scale
/// like a real dimension. Pure, so what Run will create and what the preview shows come from the same plan.
/// </summary>
public static class PreviewGeometry
{
    /// <summary>Half the witness line's length, in paper mm.</summary>
    public const double WitnessPaperMm = 2.5;

    /// <summary>Half the tick's length, in paper mm.</summary>
    public const double TickPaperMm = 1.2;

    public static IReadOnlyList<(Pt2 A, Pt2 B)> Lines(IEnumerable<DimensionString> strings, int scale)
    {
        var lines = new List<(Pt2, Pt2)>();
        double witness = WitnessPaperMm * scale, tick = TickPaperMm * scale;
        foreach (DimensionString s in strings)
        {
            double total = s.Total;
            if (total < 1e-6)
            {
                continue;
            }

            Pt2 d = PlanGeometry.Scale(PlanGeometry.Sub(s.LineEnd, s.LineStart), 1 / total);
            Pt2 n = PlanGeometry.Perp(d);
            Pt2 slash = PlanGeometry.Scale(PlanGeometry.Add(d, n), tick / Math.Sqrt(2));
            lines.Add((s.LineStart, s.LineEnd));
            double at = 0;
            for (int i = 0; i <= s.Segments.Count; i++)
            {
                Pt2 p = PlanGeometry.Add(s.LineStart, PlanGeometry.Scale(d, at));
                lines.Add((PlanGeometry.Sub(p, PlanGeometry.Scale(n, witness)), PlanGeometry.Add(p, PlanGeometry.Scale(n, witness))));
                lines.Add((PlanGeometry.Sub(p, slash), PlanGeometry.Add(p, slash)));
                if (i < s.Segments.Count)
                {
                    at += s.Segments[i];
                }
            }
        }

        return lines;
    }
}
