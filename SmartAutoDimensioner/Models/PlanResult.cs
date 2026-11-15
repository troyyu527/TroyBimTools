namespace SmartAutoDimensioner.Models;

/// <summary>An element the planner left out, and why (F7).</summary>
public sealed record SkippedItem(long ElementId, string Name, string Reason);

/// <summary>What the planner produced for one view: the strings to create and the elements it skipped.</summary>
public sealed record PlanResult(IReadOnlyList<DimensionString> Strings, IReadOnlyList<SkippedItem> Skipped)
{
    public static readonly PlanResult Empty = new(Array.Empty<DimensionString>(), Array.Empty<SkippedItem>());

    public PlanResult Concat(PlanResult other) => new(Strings.Concat(other.Strings).ToList(), Skipped.Concat(other.Skipped).ToList());
}
