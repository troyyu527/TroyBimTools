namespace ModelHealthChecker.Engine.Models;

/// <summary>What a number measures, so a rule's unit can be checked against the parameter's.</summary>
public enum Dimension
{
    /// <summary>A plain number (integer, count, ratio): the rule gives no unit.</summary>
    Number,
    Length,
    Area,
    Volume,

    /// <summary>A measured value this engine doesn't convert (angle, currency, …): range rules refuse it.</summary>
    Unsupported,
}

/// <summary>
/// Converts rule values between the units a BIM manager types ("mm", "m2", …) and Revit's internal
/// units (feet, square feet, cubic feet). Pure arithmetic, so it is unit-tested without Revit.
/// </summary>
public static class UnitConversion
{
    private const double FeetPerMetre = 1 / 0.3048;

    // Factor = internal units per one rule unit.
    private static readonly Dictionary<string, (Dimension Dimension, double Factor)> Units =
        new(StringComparer.OrdinalIgnoreCase)
        {
            [""] = (Dimension.Number, 1),
            ["mm"] = (Dimension.Length, FeetPerMetre / 1000),
            ["cm"] = (Dimension.Length, FeetPerMetre / 100),
            ["m"] = (Dimension.Length, FeetPerMetre),
            ["in"] = (Dimension.Length, 1.0 / 12),
            ["ft"] = (Dimension.Length, 1),
            ["m2"] = (Dimension.Area, FeetPerMetre * FeetPerMetre),
            ["ft2"] = (Dimension.Area, 1),
            ["m3"] = (Dimension.Volume, FeetPerMetre * FeetPerMetre * FeetPerMetre),
            ["ft3"] = (Dimension.Volume, 1),
        };

    /// <summary>The units a rule may use ("" for plain numbers).</summary>
    public static IReadOnlyCollection<string> KnownUnits => Units.Keys;

    public static bool TryGetDimension(string? unit, out Dimension dimension)
    {
        bool known = Units.TryGetValue(unit ?? "", out var entry);
        dimension = entry.Dimension;
        return known;
    }

    /// <summary>A value in the rule's unit → Revit's internal unit.</summary>
    public static double ToInternal(double value, string? unit) => value * Units[unit ?? ""].Factor;

    /// <summary>A value in Revit's internal unit → the rule's unit.</summary>
    public static double FromInternal(double value, string? unit) => value / Units[unit ?? ""].Factor;

    /// <summary>
    /// The dimension of a parameter from its storage type and spec id
    /// ("Double" + "autodesk.spec.aec:length-2.0.1" → Length). Integers are plain numbers; a Double is a
    /// plain number only when its spec is "number" or missing; any other spec (angle, currency, …) and
    /// String or ElementId storage are Unsupported.
    /// </summary>
    public static Dimension DimensionOf(string storageType, string? dataType)
    {
        if (storageType == "Integer")
        {
            return Dimension.Number;
        }

        if (storageType != "Double")
        {
            return Dimension.Unsupported; // String and ElementId values aren't numbers to compare.
        }

        if (string.IsNullOrEmpty(dataType))
        {
            return Dimension.Number;
        }

        // The part after the last ':' and before the version: "length-2.0.1" → "length".
        string name = dataType[(dataType.LastIndexOf(':') + 1)..];
        int dash = name.LastIndexOf('-');
        if (dash > 0)
        {
            name = name[..dash];
        }

        return name switch
        {
            "length" => Dimension.Length,
            "area" => Dimension.Area,
            "volume" => Dimension.Volume,
            "number" => Dimension.Number,
            _ => Dimension.Unsupported,
        };
    }
}
