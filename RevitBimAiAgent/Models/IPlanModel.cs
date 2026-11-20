using RevitBimAiAgent.Protocol;

namespace RevitBimAiAgent.Models;

/// <summary>
/// A parameter of one element, as a plan needs it. When the parameter is on the element's type, <paramref name="TypeId"/>
/// is set: the plan changes the type (and so every element of it, <paramref name="TypeInstances"/>).
/// </summary>
/// <param name="StorageType">"String", "Double", "Integer" or "ElementId".</param>
/// <param name="Before">The value as Revit shows it now; null when it has none.</param>
/// <param name="SpecTypeId">What a number measures (length, area…); null for text and plain numbers.</param>
public sealed record PlanTarget(
    string Parameter,
    string StorageType,
    bool IsYesNo,
    bool IsReadOnly,
    string? Before,
    string? SpecTypeId = null,
    long? TypeId = null,
    string? TypeName = null,
    int TypeInstances = 0);

/// <summary>What <see cref="ChangePlanBuilder"/> reads from a model: Revit's document in the add-in, the fact snapshots in tests.</summary>
public interface IPlanModel
{
    IReadOnlyList<GridInfo> Grids { get; }

    IReadOnlyList<LevelInfo> Levels { get; }

    IReadOnlyList<long> Selection { get; }

    /// <summary>The project's length unit for a bare number ("mm", "ft", "m", "in", "cm").</summary>
    string LengthUnit { get; }

    /// <summary>The types of a category ("Walls", "Structural Columns"); none when the model has no such category.</summary>
    IReadOnlyList<TypeInfo> Types(string category);

    /// <summary>"Door D101", "Wall 341552"; null when there is no element with this id.</summary>
    string? ElementName(long id);

    /// <summary>The element's parameter (on it, else on its type); null when neither has it.</summary>
    PlanTarget? Target(long id, string parameter);

    /// <summary>
    /// A number for a parameter of this spec, with or without its unit ("3000 mm", "10' 6\"", "12") → Revit's internal
    /// value and how Revit shows it; null when the text isn't one.
    /// </summary>
    (double Internal, string Shown)? ParseNumber(string? specTypeId, string text);

    /// <summary>A length as Revit shows it in this project ("4000", "13' - 1 1/2\"").</summary>
    string ShowLength(double mm);
}
