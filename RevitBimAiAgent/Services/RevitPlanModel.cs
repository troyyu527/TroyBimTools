using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitBimAiAgent.Models;
using RevitBimAiAgent.Protocol;
using TroyBimTools.Common.Parameters;

namespace RevitBimAiAgent.Services;

/// <summary><see cref="IPlanModel"/> over the open document. Revit's thread only; read-only.</summary>
public sealed class RevitPlanModel(UIDocument uiDocument) : IPlanModel
{
    private readonly Document _doc = uiDocument.Document;
    private IReadOnlyList<GridInfo>? _grids;
    private IReadOnlyList<LevelInfo>? _levels;

    public IReadOnlyList<GridInfo> Grids => _grids ??= ModelQuery.GridRows(_doc).ToList();

    public IReadOnlyList<LevelInfo> Levels => _levels ??= ModelQuery.LevelRows(_doc).ToList();

    public IReadOnlyList<long> Selection => uiDocument.Selection.GetElementIds().Select(id => id.Value).ToList();

    /// <summary>The project's length unit, for a number given without one.</summary>
    public string LengthUnit
    {
        get
        {
            string unit = _doc.GetUnits().GetFormatOptions(SpecTypeId.Length).GetUnitTypeId().TypeId;
            return unit == UnitTypeId.Millimeters.TypeId ? "mm"
                : unit == UnitTypeId.Centimeters.TypeId ? "cm"
                : unit == UnitTypeId.Meters.TypeId || unit == UnitTypeId.MetersCentimeters.TypeId ? "m"
                : unit == UnitTypeId.Inches.TypeId || unit == UnitTypeId.FractionalInches.TypeId ? "in"
                : "ft";
        }
    }

    public IReadOnlyList<TypeInfo> Types(string category)
    {
        Category? found = null;
        foreach (Category c in _doc.Settings.Categories)
        {
            if (c.Name == category)
            {
                found = c;
                break;
            }
        }

        return found is null ? [] : ModelQuery.TypeRows(_doc, found).ToList();
    }

    public string? ElementName(long id) =>
        _doc.GetElement(new ElementId(id)) is { } element and not ElementType
            ? ChangePlanBuilder.ElementLabel(element.Category?.Name, element.get_Parameter(BuiltInParameter.ALL_MODEL_MARK)?.AsString(), id)
            : null;

    public PlanTarget? Target(long id, string parameter)
    {
        Element element = _doc.GetElement(new ElementId(id));
        Parameter? found = ModelQuery.Lookup(_doc, element, parameter);
        if (found is null)
        {
            return null;
        }

        string storage = found.StorageType.ToString();
        string? spec = found.Definition.GetDataType() is { } dataType && !string.IsNullOrEmpty(dataType.TypeId) ? dataType.TypeId : null;
        var target = new PlanTarget(found.Definition.Name, storage, ParameterUnits.IsYesNo(storage, spec), found.IsReadOnly,
            ModelQuery.TextOf(_doc, found), spec);
        if (found.Element is ElementType type && type.Id != element.Id)
        {
            int instances = new FilteredElementCollector(_doc).WhereElementIsNotElementType().Where(e => e.GetTypeId() == type.Id).Count();
            return target with { TypeId = type.Id.Value, TypeName = type.Name, TypeInstances = instances };
        }

        return target;
    }

    /// <summary>Revit's own parser: "3000 mm", "10' 6\"", or a bare number in the project's unit.</summary>
    public (double Internal, string Shown)? ParseNumber(string? specTypeId, string text)
    {
        Units units = _doc.GetUnits();
        if (specTypeId is not null && new ForgeTypeId(specTypeId) is var spec && UnitUtils.IsMeasurableSpec(spec))
        {
            return ParameterUnits.TryParseInternal(units, spec, text, out double value)
                ? (value, UnitFormatUtils.Format(units, spec, value, false))
                : null;
        }

        ParseResult plain = ValueParser.Parse(CellValue.Of(text), "Double", false, System.Globalization.CultureInfo.CurrentCulture);
        return plain.IsValid ? (plain.Value!.Number!.Value, ValueParser.Show(plain.Value)) : null;
    }

    public string ShowLength(double mm) =>
        UnitFormatUtils.Format(_doc.GetUnits(), SpecTypeId.Length, UnitUtils.ConvertToInternalUnits(mm, UnitTypeId.Millimeters), false);
}
