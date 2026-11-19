using System.Globalization;

namespace RevitBimAiAgent.Protocol;

/// <summary>The comparisons find_elements understands.</summary>
public static class ConditionOps
{
    public const string EqualTo = "equals";
    public const string NotEqualTo = "not_equals";
    public const string Contains = "contains";
    public const string GreaterThan = "greater_than";
    public const string LessThan = "less_than";
    public const string HasValue = "has_value";
    public const string IsEmpty = "is_empty";

    public static readonly IReadOnlyList<string> All = [EqualTo, NotEqualTo, Contains, GreaterThan, LessThan, HasValue, IsEmpty];
}

/// <summary>
/// A parameter filter: compares an element's value (its text as Revit shows it, and its number when it has one)
/// with <see cref="Value"/>. A missing parameter counts as empty. Numbers compare in whatever units the caller
/// converted both sides to.
/// </summary>
public sealed record ParameterCondition(string Parameter, string Op, string? Value)
{
    private const double Tolerance = 1e-6;

    /// <summary>The condition from a tool's arguments; null when there is none. Bad arguments are errors meant for the user.</summary>
    /// <exception cref="InvalidOperationException">An op or value without a parameter, an unknown op, or a missing value.</exception>
    public static ParameterCondition? From(string? parameter, string? op, string? value)
    {
        if (string.IsNullOrWhiteSpace(parameter))
        {
            // A comparison alone, with nothing to compare, means no condition (small models send "op": "equals" with a type)
            if (!string.IsNullOrWhiteSpace(value))
            {
                throw new InvalidOperationException("A condition needs the parameter's name (for a type name, use \"type\").");
            }

            return null;
        }

        string resolved = string.IsNullOrWhiteSpace(op)
            ? (string.IsNullOrWhiteSpace(value) ? ConditionOps.HasValue : ConditionOps.EqualTo)
            : op.Trim().ToLowerInvariant().Replace(' ', '_');
        if (!ConditionOps.All.Contains(resolved))
        {
            throw new InvalidOperationException($"Unknown comparison \"{op}\". Use one of: {string.Join(", ", ConditionOps.All)}.");
        }

        if (resolved is not (ConditionOps.HasValue or ConditionOps.IsEmpty) && value is null)
        {
            throw new InvalidOperationException($"\"{resolved}\" needs a value to compare with.");
        }

        return new ParameterCondition(parameter.Trim(), resolved, value?.Trim());
    }

    /// <summary>Whether this needs <see cref="Value"/> as a number.</summary>
    public bool NeedsNumber => Op is ConditionOps.GreaterThan or ConditionOps.LessThan or ConditionOps.EqualTo or ConditionOps.NotEqualTo;

    /// <summary>Whether an element's value matches.</summary>
    /// <param name="found">The element (or its type) has the parameter.</param>
    /// <param name="text">Its value as Revit shows it.</param>
    /// <param name="number">Its numeric value, if it is a number.</param>
    /// <param name="valueNumber"><see cref="Value"/> as a number in the same units as <paramref name="number"/>, if it is one.</param>
    public bool Matches(bool found, string? text, double? number, double? valueNumber)
    {
        bool empty = !found || (string.IsNullOrWhiteSpace(text) && number is null);
        return Op switch
        {
            ConditionOps.HasValue => !empty,
            ConditionOps.IsEmpty => empty,
            ConditionOps.EqualTo => !empty && AreEqual(text, number, valueNumber),
            ConditionOps.NotEqualTo => empty || !AreEqual(text, number, valueNumber),
            ConditionOps.Contains => text?.Contains(Value!, StringComparison.OrdinalIgnoreCase) == true,
            ConditionOps.GreaterThan => !empty && number is { } n && valueNumber is { } v && n > v + Tolerance,
            ConditionOps.LessThan => !empty && number is { } n2 && valueNumber is { } v2 && n2 < v2 - Tolerance,
            _ => false,
        };
    }

    /// <summary><see cref="Value"/> read as a plain number (invariant culture), if it is one.</summary>
    public double? PlainNumber() =>
        double.TryParse(Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double result) ? result : null;

    private bool AreEqual(string? text, double? number, double? valueNumber) =>
        number is { } n && valueNumber is { } v
            ? Math.Abs(n - v) <= Tolerance * Math.Max(1, Math.Abs(v))
            : string.Equals(text?.Trim(), Value, StringComparison.OrdinalIgnoreCase);
}
