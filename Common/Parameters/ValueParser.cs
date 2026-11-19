using System.Globalization;

namespace TroyBimTools.Common.Parameters;

/// <summary>
/// Turns a value (a workbook cell, or text the user typed) into the value a parameter can take, by storage
/// type ("String", "Double", "Integer", "ElementId"): text as is; numbers (in the display unit) from a number
/// or from text in the user's culture, then invariant; whole numbers for Integer; Yes/No for Yes/No parameters.
/// Pure: unit conversion to Revit's internal units is <see cref="ParameterUnits"/>' job.
/// </summary>
public static class ValueParser
{
    public static ParseResult Parse(CellValue cell, string storageType, bool isYesNo, CultureInfo culture)
    {
        bool empty = cell.Number is null && string.IsNullOrWhiteSpace(cell.Text);
        switch (storageType)
        {
            case "String":
                return ParseResult.Valid(CellValue.Of(cell.Number is { } n ? n.ToString(CultureInfo.InvariantCulture) : cell.Text ?? ""));

            case "Integer" when isYesNo:
                if (empty)
                {
                    return ParseResult.Invalid("Yes/No can't be empty");
                }

                return (cell.Number, cell.Text?.Trim().ToLowerInvariant()) switch
                {
                    (1, _) or (_, "yes" or "true" or "1") => ParseResult.Valid(CellValue.Of("Yes")),
                    (0, _) or (_, "no" or "false" or "0") => ParseResult.Valid(CellValue.Of("No")),
                    _ => ParseResult.Invalid($"\"{Show(cell)}\" is not Yes or No"),
                };

            case "Integer":
                if (Number(cell, culture) is not { } whole || whole != Math.Round(whole))
                {
                    return ParseResult.Invalid(empty ? "A whole number can't be empty" : $"\"{Show(cell)}\" is not a whole number");
                }

                return ParseResult.Valid(CellValue.Of(whole));

            case "Double":
                return Number(cell, culture) is { } number && double.IsFinite(number)
                    ? ParseResult.Valid(CellValue.Of(number))
                    : ParseResult.Invalid(empty ? "A number can't be empty" : $"\"{Show(cell)}\" is not a number");

            default:
                return ParseResult.Invalid("This kind of value is read-only");
        }
    }

    /// <summary>Whether two values are the same: numbers within a millionth (Excel keeps 15 digits), text exactly, empty = "".</summary>
    public static bool Same(CellValue a, CellValue b)
    {
        if (a.Number is { } x && b.Number is { } y)
        {
            return Math.Abs(x - y) <= 1e-6 * Math.Max(1, Math.Max(Math.Abs(x), Math.Abs(y)));
        }

        if (a.Number is not null || b.Number is not null)
        {
            return false;
        }

        return string.Equals(a.Text ?? "", b.Text ?? "", StringComparison.Ordinal);
    }

    public static string Show(CellValue v) => v.Number is { } n ? n.ToString("0.######", CultureInfo.InvariantCulture) : v.Text ?? "";

    private static double? Number(CellValue cell, CultureInfo culture)
    {
        if (cell.Number is { } n)
        {
            return n;
        }

        string text = (cell.Text ?? "").Trim();
        if (text.Length == 0)
        {
            return null;
        }

        return double.TryParse(text, NumberStyles.Float | NumberStyles.AllowThousands, culture, out double local) ? local
            : double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double invariant) ? invariant
            : null;
    }
}

/// <summary>A parsed value, or why the text can't be used.</summary>
public sealed record ParseResult(CellValue? Value, string? Error)
{
    public bool IsValid => Error is null;

    public static ParseResult Valid(CellValue value) => new(value, null);

    public static ParseResult Invalid(string error) => new(null, error);
}
