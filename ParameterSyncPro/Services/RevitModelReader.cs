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

    private static IEnumerable<ParameterInfo> InfosOf(Document doc, Element element, bool isType)
    {
        foreach (Parameter parameter in element.Parameters)
        {
            yield return InfoOf(doc, parameter, KeyOf(parameter), isType);
        }
    }

    private static string KeyOf(Parameter parameter)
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
