namespace ModelHealthChecker.Engine.Models;

/// <summary>What went wrong with an element.</summary>
public enum IssueKind
{
    /// <summary>The element (or its type) doesn't have the parameter at all.</summary>
    MissingParameter,

    /// <summary>The parameter exists but is empty.</summary>
    MissingValue,

    /// <summary>The value doesn't match the rule's pattern.</summary>
    InvalidFormat,

    /// <summary>The value isn't in the rule's list.</summary>
    NotAllowed,

    /// <summary>The number is outside the rule's range.</summary>
    OutOfRange,

    /// <summary>A type rule on an element that has no type.</summary>
    NoType,

    /// <summary>Another element of the same category has the same Mark.</summary>
    DuplicateMark,

    /// <summary>Revit itself warns about the element (doc.GetWarnings()).</summary>
    RevitWarning,

    /// <summary>A CAD file imported into the model instead of linked.</summary>
    ImportedCad,

    /// <summary>An instance of an in-place family.</summary>
    InPlaceFamily,

    /// <summary>A room that exists but isn't placed in any plan.</summary>
    UnplacedRoom,

    /// <summary>A placed room with no area (not enclosed by bounding elements).</summary>
    NotEnclosedRoom,

    /// <summary>A duct or pipe with a connector connected to nothing.</summary>
    OpenEnd,

    /// <summary>An electrical device or fixture with a power connector that no circuit includes.</summary>
    NotOnCircuit,
}

/// <summary>One finding about one element.</summary>
/// <param name="RuleId">The rule's id, or a built-in check's id such as "BUILTIN-DUPLICATE-MARK".</param>
/// <param name="IsTypeParameter">True when the value lives on the type, so every instance of it shares the problem.</param>
/// <param name="Value">The value found, as Revit shows it (null when missing).</param>
/// <param name="Detail">Why it failed, with numbers and units, e.g. "0 mm (minimum 815 mm)".</param>
public sealed record Issue(
    string RuleId,
    IssueKind Kind,
    Severity Severity,
    long ElementId,
    string UniqueId,
    string Category,
    string? FamilyName,
    string? TypeName,
    string? LevelName,
    long? TypeId,
    string? ParameterName,
    string? ParameterKey,
    bool IsTypeParameter,
    string? Value,
    string Message,
    string? Detail);
