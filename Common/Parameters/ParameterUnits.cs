using Autodesk.Revit.DB;

namespace TroyBimTools.Common.Parameters;

/// <summary>
/// Reads and writes parameter values in the units a person sees: the project's display unit for measured
/// numbers, Yes/No for Yes/No parameters, Revit's internal units only inside. Must run on Revit's thread.
/// </summary>
public static class ParameterUnits
{
    /// <summary>
    /// The unit numbers are written in for a parameter ("Double" storage with a measurable spec): the project's
    /// display unit, except composite ones that aren't a single number (feet-and-fractional-inches → feet,
    /// fractional inches → inches, m+cm → meters). Null for text, integers and plain numbers.
    /// </summary>
    public static ForgeTypeId? NumericUnit(Units units, string storageType, string? specTypeId)
    {
        if (storageType != "Double" || specTypeId is null)
        {
            return null;
        }

        var spec = new ForgeTypeId(specTypeId);
        if (!UnitUtils.IsMeasurableSpec(spec))
        {
            return null;
        }

        ForgeTypeId unit = units.GetFormatOptions(spec).GetUnitTypeId();
        return unit.TypeId == UnitTypeId.FeetFractionalInches.TypeId ? UnitTypeId.Feet
            : unit.TypeId == UnitTypeId.FractionalInches.TypeId ? UnitTypeId.Inches
            : unit.TypeId == UnitTypeId.MetersCentimeters.TypeId ? UnitTypeId.Meters
            : unit;
    }

    public static bool IsYesNo(string storageType, string? specTypeId) =>
        storageType == "Integer" && specTypeId == SpecTypeId.Boolean.YesNo.TypeId;

    /// <summary>A parameter's value in <paramref name="unit"/> (null: as stored), Yes/No as text, an ElementId as the name Revit shows.</summary>
    public static CellValue ValueOf(Parameter parameter, ForgeTypeId? unit, bool isYesNo)
    {
        if (!parameter.HasValue)
        {
            return CellValue.Empty;
        }

        return parameter.StorageType switch
        {
            StorageType.Double when unit is not null => CellValue.Of(UnitUtils.ConvertFromInternalUnits(parameter.AsDouble(), unit)),
            StorageType.Double => CellValue.Of(parameter.AsDouble()),
            StorageType.Integer when isYesNo => CellValue.Of(parameter.AsInteger() == 1 ? "Yes" : "No"),
            StorageType.Integer => CellValue.Of(parameter.AsInteger()),
            StorageType.String => CellValue.Of(parameter.AsString()),
            _ => CellValue.Of(parameter.AsValueString()),
        };
    }

    /// <summary>
    /// Sets a value parsed by <see cref="ValueParser"/> (numbers in <paramref name="unit"/>). Returns Revit's
    /// answer (false: refused); Revit's own exceptions pass through. ElementId parameters are never set.
    /// </summary>
    public static bool Set(Parameter parameter, CellValue value, ForgeTypeId? unit) => parameter.StorageType switch
    {
        StorageType.String => parameter.Set(value.Text ?? ""),
        StorageType.Double => parameter.Set(unit is null ? value.Number!.Value : UnitUtils.ConvertToInternalUnits(value.Number!.Value, unit)),
        StorageType.Integer when value.Text is "Yes" or "No" => parameter.Set(value.Text == "Yes" ? 1 : 0),
        StorageType.Integer => parameter.Set((int)Math.Round(value.Number!.Value)),
        _ => false,
    };

    /// <summary>
    /// Text with its own unit ("3000 mm", "10' 6\"", "2.5 m"; a bare number is in the project's unit) → Revit's
    /// internal units, as Revit's own fields parse it. False when Revit can't read it.
    /// </summary>
    public static bool TryParseInternal(Units units, ForgeTypeId spec, string text, out double value) =>
        UnitFormatUtils.TryParse(units, spec, text, out value);
}
