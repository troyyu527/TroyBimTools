using Autodesk.Revit.DB;
using ParameterSyncPro.Models;
using ElementRecord = ParameterSyncPro.Models.ElementRecord; // Revit has its own ElementRecord

namespace ParameterSyncPro.Services;

/// <summary>Reads categories, parameter catalogs and element values from a Revit document into plain models.</summary>
public sealed class RevitModelReader
{
    /// <summary>The categories the snapshot reads (Step 1, task 5).</summary>
    public static readonly IReadOnlyList<BuiltInCategory> SnapshotCategories = new[]
    {
        BuiltInCategory.OST_Doors,
        BuiltInCategory.OST_Walls,
        BuiltInCategory.OST_MechanicalEquipment,
        BuiltInCategory.OST_Furniture,
        BuiltInCategory.OST_PlumbingFixtures,
    };

    /// <summary>
    /// The model categories that have elements, with their counts, by name (F2). Only categories that can
    /// take bound parameters are listed: those are the ones whose parameters can be synced.
    /// </summary>
    public IReadOnlyList<CategoryInfo> ReadCategories(Document doc) =>
        new FilteredElementCollector(doc).WhereElementIsNotElementType()
            .Where(e => e.Category is { CategoryType: CategoryType.Model, AllowsBoundParameters: true } c
                        && c.BuiltInCategory != BuiltInCategory.INVALID)
            .GroupBy(e => e.Category!.BuiltInCategory)
            .Select(g => new CategoryInfo(g.Key.ToString(), g.First().Category!.Name, g.Count()))
            .OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

    /// <summary>Every instance parameter of the category's elements and every type parameter of their types (F2).</summary>
    public IReadOnlyList<ParameterInfo> ReadParameters(Document doc, BuiltInCategory category)
    {
        List<Element> elements = new FilteredElementCollector(doc).OfCategory(category).WhereElementIsNotElementType().ToList();
        IEnumerable<Element> types = elements.Select(e => e.GetTypeId()).Distinct()
            .Select(doc.GetElement).OfType<ElementType>();
        return ParameterCatalog.Merge(elements.SelectMany(e => InfosOf(doc, e, isType: false))
            .Concat(types.SelectMany(t => InfosOf(doc, t, isType: true))));
    }

    /// <summary>
    /// The export data of one category (F3): a column per chosen parameter and a row per element, numbers
    /// converted from Revit's internal units to the project's display unit with UnitUtils (not
    /// AsValueString, which rounds), so they stay editable numbers in Excel.
    /// </summary>
    public CategorySheet ReadSheet(Document doc, CategoryInfo category, IReadOnlyList<ParameterInfo> parameters)
    {
        IEnumerable<Element> elements = new FilteredElementCollector(doc).OfCategory(Enum.Parse<BuiltInCategory>(category.BuiltInCategory))
            .WhereElementIsNotElementType();
        (List<ExportColumn> columns, List<SheetRow> rows) = ReadRows(doc, elements, parameters);
        return new CategorySheet(category, columns, rows);
    }

    /// <summary>
    /// The model side of an imported sheet (F4): finds its elements by UniqueId, takes their category from
    /// them (the most common one), matches each column's key in that category's catalog, and reads the
    /// current values in the same units the export used. Missing UniqueIds are left out (Not found).
    /// </summary>
    public ModelSide ReadModelSide(Document doc, IReadOnlyCollection<string> uniqueIds, IReadOnlyList<(string Key, bool IsType)> columns)
    {
        List<Element> found = uniqueIds.Select(doc.GetElement).Where(e => e is not null && e is not ElementType).ToList()!;
        Category? category = found.Select(e => e.Category).Where(c => c is not null)
            .GroupBy(c => c.BuiltInCategory).OrderByDescending(g => g.Count()).FirstOrDefault()?.First();
        if (category is null)
        {
            return new ModelSide(null, new Dictionary<string, ModelColumn>(), new Dictionary<string, SheetRow>());
        }

        IReadOnlyList<ParameterInfo> catalog = ReadParameters(doc, category.BuiltInCategory);
        List<ParameterInfo> matched = columns
            .Select(c => catalog.FirstOrDefault(p => p.Key == c.Key && p.IsType == c.IsType))
            .OfType<ParameterInfo>().ToList();
        (List<ExportColumn> exportColumns, List<SheetRow> rows) = ReadRows(doc, found.Where(e => e.Category?.BuiltInCategory == category.BuiltInCategory), matched);

        int count = new FilteredElementCollector(doc).OfCategory(category.BuiltInCategory).WhereElementIsNotElementType().GetElementCount();
        return new ModelSide(new CategoryInfo(category.BuiltInCategory.ToString(), category.Name, count),
            exportColumns.ToDictionary(c => c.Id, c => new ModelColumn(c.Parameter, c.UnitLabel, c.IsYesNo)),
            rows.ToDictionary(r => r.UniqueId));
    }

    /// <summary>The columns for the parameters and a row per element with their values in display units.</summary>
    private static (List<ExportColumn> Columns, List<SheetRow> Rows) ReadRows(Document doc, IEnumerable<Element> elements, IReadOnlyList<ParameterInfo> parameters)
    {
        Units units = doc.GetUnits();
        var columns = parameters.Select(p => (Info: p, Unit: NumericUnit(units, p))).ToList();
        List<ExportColumn> exportColumns = columns.Select(c => new ExportColumn(c.Info,
            c.Unit is null ? null : LabelUtils.GetLabelForUnit(c.Unit), IsYesNo(c.Info))).ToList();

        var typeCache = new Dictionary<long, Dictionary<string, Parameter>>();
        var rows = new List<SheetRow>();
        foreach (Element element in elements)
        {
            Dictionary<string, Parameter> own = ParametersByKey(element);
            Element? type = doc.GetElement(element.GetTypeId());
            Dictionary<string, Parameter>? typeParameters = type is null ? null
                : typeCache.TryGetValue(type.Id.Value, out var cached) ? cached
                : typeCache[type.Id.Value] = ParametersByKey(type);

            var values = new Dictionary<string, CellValue>();
            for (int i = 0; i < columns.Count; i++)
            {
                Dictionary<string, Parameter>? source = columns[i].Info.IsType ? typeParameters : own;
                if (source is not null && source.TryGetValue(columns[i].Info.Key, out Parameter? parameter))
                {
                    values[exportColumns[i].Id] = CellOf(parameter, columns[i].Unit, exportColumns[i].IsYesNo);
                }
            }

            rows.Add(new SheetRow(element.UniqueId, element.Id.Value, (type as ElementType)?.FamilyName, type?.Name, values, type?.Id.Value));
        }

        return (exportColumns, rows);
    }

    /// <summary>
    /// The unit numbers are written in: the project's display unit, except composite ones that aren't a
    /// single number (feet-and-fractional-inches → feet, fractional inches → inches, m+cm → meters).
    /// </summary>
    internal static ForgeTypeId? NumericUnit(Units units, ParameterInfo p)
    {
        if (p.StorageType != "Double" || p.SpecTypeId is null)
        {
            return null;
        }

        var spec = new ForgeTypeId(p.SpecTypeId);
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

    /// <summary>A parameter's value now, in the same form the export and the preview use (display units, Yes/No).</summary>
    internal static CellValue CurrentValue(Units units, Parameter parameter, ParameterInfo info) =>
        CellOf(parameter, NumericUnit(units, info), IsYesNo(info));

    private static bool IsYesNo(ParameterInfo p) =>
        p.StorageType == "Integer" && p.SpecTypeId == SpecTypeId.Boolean.YesNo.TypeId;

    private static CellValue CellOf(Parameter parameter, ForgeTypeId? unit, bool isYesNo)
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
            _ => CellValue.Of(parameter.AsValueString()), // ElementId: the name Revit shows (read-only column)
        };
    }

    /// <summary>The element's parameters by key; the first wins when two share a name-only key.</summary>
    private static Dictionary<string, Parameter> ParametersByKey(Element element)
    {
        var result = new Dictionary<string, Parameter>();
        foreach (Parameter parameter in element.Parameters)
        {
            result.TryAdd(KeyOf(parameter), parameter);
        }

        return result;
    }

    private static IEnumerable<ParameterInfo> InfosOf(Document doc, Element element, bool isType)
    {
        foreach (Parameter parameter in element.Parameters)
        {
            yield return InfoOf(doc, parameter, KeyOf(parameter), isType);
        }
    }

    internal static string KeyOf(Parameter parameter)
    {
        string? builtIn = (parameter.Definition as InternalDefinition)?.BuiltInParameter.ToString();
        return ParamKey.For(builtIn, parameter.IsShared ? parameter.GUID : null, parameter.Definition.Name);
    }

    /// <summary>A snapshot: per category the count, the catalog, and the values of up to <paramref name="maxElements"/> elements and their types.</summary>
    public ModelFacts ReadFacts(Document doc, IEnumerable<BuiltInCategory> categories, int maxElements)
    {
        var result = new List<CategoryFacts>();
        foreach (BuiltInCategory category in categories)
        {
            List<Element> all = new FilteredElementCollector(doc).OfCategory(category).WhereElementIsNotElementType().ToList();
            List<Element> sample = all.Take(maxElements).ToList();
            List<Element> types = sample.Select(e => doc.GetElement(e.GetTypeId())).OfType<ElementType>()
                .DistinctBy(t => t.Id.Value).Cast<Element>().ToList();

            var catalog = new List<ParameterInfo>();
            List<ElementRecord> elements = sample.Select(e => ToRecord(doc, e, isType: false, catalog)).ToList();
            List<ElementRecord> typeRecords = types.Select(t => ToRecord(doc, t, isType: true, catalog)).ToList();

            result.Add(new CategoryFacts(category.ToString(), Category.GetCategory(doc, category)?.Name ?? category.ToString(),
                all.Count, ParameterCatalog.Merge(catalog), elements, typeRecords));
        }

        string? lengthUnit = doc.GetUnits().GetFormatOptions(SpecTypeId.Length).GetUnitTypeId().TypeId;
        return new ModelFacts(ModelFacts.CurrentSchema, doc.Title, doc.Application.VersionBuild, lengthUnit, result);
    }

    /// <summary>The element's values by key; every parameter seen is added to the category's catalog.</summary>
    private static ElementRecord ToRecord(Document doc, Element element, bool isType, List<ParameterInfo> catalog)
    {
        var values = new Dictionary<string, ParamValue>();
        foreach (Parameter parameter in element.Parameters)
        {
            string key = KeyOf(parameter);
            if (values.ContainsKey(key))
            {
                continue; // two parameters with one name and no id: the first wins, like a name lookup would
            }

            values[key] = new ParamValue(TextOf(parameter), NumberOf(parameter), parameter.HasValue);
            catalog.Add(InfoOf(doc, parameter, key, isType));
        }

        Element? type = isType ? null : doc.GetElement(element.GetTypeId());
        return new ElementRecord(element.UniqueId, element.Id.Value, isType ? null : type?.Id.Value,
            isType ? (element as ElementType)?.FamilyName : (type as ElementType)?.FamilyName,
            isType ? element.Name : type?.Name, values);
    }

    private static ParameterInfo InfoOf(Document doc, Parameter parameter, string key, bool isType)
    {
        ForgeTypeId? spec = SpecOf(parameter.Definition);
        string? unit = spec is not null && UnitUtils.IsMeasurableSpec(spec)
            ? doc.GetUnits().GetFormatOptions(spec).GetUnitTypeId().TypeId
            : null;
        return new ParameterInfo(key, parameter.Definition.Name, isType, parameter.StorageType.ToString(),
            spec?.TypeId, unit, parameter.IsReadOnly);
    }

    private static ForgeTypeId? SpecOf(Definition definition)
    {
        try
        {
            ForgeTypeId id = definition.GetDataType();
            return string.IsNullOrEmpty(id.TypeId) ? null : id;
        }
        catch (Autodesk.Revit.Exceptions.InvalidOperationException)
        {
            return null;
        }
    }

    private static string? TextOf(Parameter parameter) =>
        parameter.StorageType == StorageType.String ? parameter.AsString() : parameter.AsValueString();

    private static double? NumberOf(Parameter parameter) => parameter.StorageType switch
    {
        StorageType.Double => parameter.AsDouble(),
        StorageType.Integer => parameter.AsInteger(),
        StorageType.ElementId => parameter.AsElementId().Value,
        _ => null,
    };
}
