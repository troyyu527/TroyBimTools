using System.Globalization;
using System.Text.RegularExpressions;

namespace RevitBimAiAgent.Protocol;

/// <summary>
/// Lengths a user types, in millimetres (pure, so it is tested without Revit): "4000 mm", "4 m", "400cm",
/// "13 ft", "13'", "13' 4\"", "13'-4 1/2\"", "6 in", "6\"", or a bare number in the project's unit.
/// Revit itself works in feet; <see cref="FeetPerMm"/> converts.
/// </summary>
public static class Lengths
{
    public const double MmPerFoot = 304.8;
    public const double FeetPerMm = 1 / MmPerFoot;

    private static readonly Dictionary<string, double> MmPer = new(StringComparer.OrdinalIgnoreCase)
    {
        ["mm"] = 1, ["millimeter"] = 1, ["millimeters"] = 1, ["millimetre"] = 1, ["millimetres"] = 1,
        ["cm"] = 10, ["centimeter"] = 10, ["centimeters"] = 10, ["centimetre"] = 10, ["centimetres"] = 10,
        ["m"] = 1000, ["meter"] = 1000, ["meters"] = 1000, ["metre"] = 1000, ["metres"] = 1000,
        ["ft"] = MmPerFoot, ["foot"] = MmPerFoot, ["feet"] = MmPerFoot, ["'"] = MmPerFoot,
        ["in"] = MmPerFoot / 12, ["inch"] = MmPerFoot / 12, ["inches"] = MmPerFoot / 12, ["\""] = MmPerFoot / 12,
    };

    // 13' 4 1/2"  ·  13'-4"  ·  13 ft 4 in  ·  -2' 6"
    private static readonly Regex FeetInches = new(
        @"^(?<sign>-)?\s*(?<ft>\d+(?:\.\d+)?)\s*(?:'|ft|feet|foot)\s*-?\s*(?:(?<in>\d+(?:\.\d+)?)?\s*(?:(?<num>\d+)\s*/\s*(?<den>\d+))?\s*(?:""|in|inch|inches)?)?$",
        RegexOptions.IgnoreCase);

    // 4000 mm  ·  -1.5 m  ·  6"  ·  1/2"  ·  4000
    private static readonly Regex Single = new(
        @"^(?<sign>-)?\s*(?:(?<n>\d+(?:\.\d+)?|\.\d+)(?:\s+(?<num>\d+)\s*/\s*(?<den>\d+))?|(?<num>\d+)\s*/\s*(?<den>\d+))\s*(?<unit>[a-zA-Z]+|'|"")?$");

    /// <summary>The units a bare number may be in: "mm", "cm", "m", "ft", "in".</summary>
    public static bool IsUnit(string unit) => MmPer.ContainsKey(unit);

    /// <summary>
    /// Text → millimetres. A bare number is in <paramref name="defaultUnit"/> (the project's length unit).
    /// False for anything else ("wide", "3 kg", empty).
    /// </summary>
    public static bool TryParseMm(string? text, string defaultUnit, out double mm)
    {
        mm = 0;
        string t = (text ?? "").Trim().Replace('’', '\'').Replace('′', '\'').Replace('”', '"').Replace('″', '"');
        if (t.Length == 0)
        {
            return false;
        }

        Match fi = FeetInches.Match(t);
        if (fi.Success && (fi.Groups["in"].Success || fi.Groups["num"].Success || Regex.IsMatch(t, @"'\s*$|(?:ft|feet|foot)\s*$", RegexOptions.IgnoreCase)))
        {
            double inches = Number(fi.Groups["in"]) + Fraction(fi.Groups["num"], fi.Groups["den"]);
            mm = (Number(fi.Groups["ft"]) * 12 + inches) * MmPerFoot / 12 * (fi.Groups["sign"].Success ? -1 : 1);
            return true;
        }

        Match single = Single.Match(t);
        if (!single.Success)
        {
            return false;
        }

        string unit = single.Groups["unit"].Success ? single.Groups["unit"].Value : defaultUnit;
        if (!MmPer.TryGetValue(unit, out double factor))
        {
            return false;
        }

        double value = Number(single.Groups["n"]) + Fraction(single.Groups["num"], single.Groups["den"]);
        mm = value * factor * (single.Groups["sign"].Success ? -1 : 1);
        return true;
    }

    /// <summary>Like <see cref="TryParseMm"/>, but an error the model can pass on when the text isn't a length.</summary>
    public static double ParseMm(string? text, string defaultUnit, string what) =>
        TryParseMm(text, defaultUnit, out double mm) ? mm
        : throw new InvalidOperationException($"\"{text}\" isn't a length for {what}; give it with a unit, e.g. \"4000 mm\" or \"13' 4\\\"\".");

    private static double Number(Group g) => g.Success && g.Value.Length > 0 ? double.Parse(g.Value, CultureInfo.InvariantCulture) : 0;

    private static double Fraction(Group numerator, Group denominator)
    {
        if (!numerator.Success || !denominator.Success)
        {
            return 0;
        }

        double d = double.Parse(denominator.Value, CultureInfo.InvariantCulture);
        return d == 0 ? 0 : double.Parse(numerator.Value, CultureInfo.InvariantCulture) / d;
    }
}
