namespace SmartAutoDimensioner.Models;

/// <summary>A dimension the run created: its planned values and the values Revit measured (N2).</summary>
public sealed record CreatedDimension(string Label, long DimensionId, IReadOnlyList<double> Planned, IReadOnlyList<double> Measured)
{
    /// <summary>True when Revit measured every segment as planned, within the tolerance (N2: 0.1 mm).</summary>
    public bool Matches(double toleranceMm = 0.1) =>
        Planned.Count == Measured.Count && Planned.Zip(Measured).All(p => Math.Abs(p.First - p.Second) <= toleranceMm);
}

/// <summary>A planned string Revit refused, and why.</summary>
public sealed record FailedString(string Label, string Reason);

/// <summary>
/// What one Run did (F7): dimensions created, strings Revit refused, elements the planner skipped, and how
/// many of the tool's earlier dimensions in the view it replaced (F8).
/// </summary>
public sealed record RunReport(IReadOnlyList<CreatedDimension> Created, IReadOnlyList<FailedString> Failed, IReadOnlyList<SkippedItem> Skipped,
    int Replaced = 0)
{
    /// <summary>One line per refused string and skipped element, for the pane's list.</summary>
    public IReadOnlyList<string> Details =>
        Failed.Select(f => $"Refused: {f.Label} — {f.Reason}")
            .Concat(Skipped.Select(s => $"Skipped: {s.Name} — {s.Reason}"))
            .ToList();

    public static readonly RunReport Nothing = new(Array.Empty<CreatedDimension>(), Array.Empty<FailedString>(), Array.Empty<SkippedItem>());

    /// <summary>One line for the pane, e.g. "10 dimensions created, 1 skipped".</summary>
    public string Summary
    {
        get
        {
            var parts = new List<string> { Created.Count == 1 ? "1 dimension created" : $"{Created.Count} dimensions created" };
            if (Failed.Count > 0)
            {
                parts.Add($"{Failed.Count} refused by Revit");
            }

            if (Skipped.Count > 0)
            {
                parts.Add($"{Skipped.Count} skipped");
            }

            if (Replaced > 0)
            {
                parts.Add($"{Replaced} earlier replaced");
            }

            int wrong = Created.Count(c => !c.Matches());
            if (wrong > 0)
            {
                parts.Add($"{wrong} measure differently than planned");
            }

            return string.Join(", ", parts);
        }
    }
}
