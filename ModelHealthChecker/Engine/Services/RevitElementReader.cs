using Autodesk.Revit.DB;
using ModelHealthChecker.Engine.Models;

namespace ModelHealthChecker.Engine.Services;

/// <summary>Reads elements of the checked categories, and their types, from a Revit document.</summary>
public sealed class RevitElementReader
{
    /// <summary>The categories the default rules and built-in checks look at.</summary>
    public static readonly IReadOnlyList<BuiltInCategory> DefaultCategories = new[]
    {
        BuiltInCategory.OST_Walls,
        BuiltInCategory.OST_Doors,
        BuiltInCategory.OST_Windows,
        BuiltInCategory.OST_Rooms,
        BuiltInCategory.OST_StructuralColumns,
    };

    /// <summary>
    /// All non-type elements of the categories plus every imported or linked CAD instance, and each of
    /// their types once.
    /// </summary>
    public (IReadOnlyList<ElementFacts> Elements, IReadOnlyList<TypeFacts> Types) Read(
        Document doc, IEnumerable<BuiltInCategory> categories)
    {
        var filter = new ElementMulticategoryFilter(categories.ToList());
        List<Element> elements = new FilteredElementCollector(doc)
            .WherePasses(filter)
            .WhereElementIsNotElementType()
            .Concat(new FilteredElementCollector(doc).OfClass(typeof(ImportInstance)))
            .ToList();

        var types = new Dictionary<long, TypeFacts>();
        var facts = new List<ElementFacts>(elements.Count);
        foreach (Element element in elements)
        {
            Element? type = doc.GetElement(element.GetTypeId());
            if (type is not null && !types.ContainsKey(type.Id.Value))
            {
                types[type.Id.Value] = new TypeFacts(type.Id.Value, type.Category?.Name ?? "(no category)",
                    (type as ElementType)?.FamilyName, type.Name, ReadParameters(type).ToList());
            }

            facts.Add(ToFacts(doc, element, type));
        }

        return (facts, types.Values.ToList());
    }

    private static ElementFacts ToFacts(Document doc, Element element, Element? type)
    {
        bool isInPlace = element is FamilyInstance instance && instance.Symbol?.Family?.IsInPlace == true;
        string? levelName = element.LevelId != ElementId.InvalidElementId ? doc.GetElement(element.LevelId)?.Name : null;

        return new ElementFacts(
            element.Id.Value,
            element.UniqueId,
            element.Category?.Name ?? "(no category)",
            element.Category?.BuiltInCategory.ToString(),
            type?.Id.Value,
            (type as ElementType)?.FamilyName,
            type?.Name,
            levelName,
            isInPlace,
            ReadParameters(element).ToList());
    }

    private static IEnumerable<ParameterFact> ReadParameters(Element element)
    {
        foreach (Parameter parameter in element.Parameters)
        {
            Definition definition = parameter.Definition;
            string? builtIn = (definition as InternalDefinition)?.BuiltInParameter.ToString();
            Guid? shared = parameter.IsShared ? parameter.GUID : null;

            yield return new ParameterFact(
                definition.Name,
                ParameterKey.For(builtIn, shared, definition.Name),
                parameter.StorageType.ToString(),
                parameter.HasValue,
                parameter.StorageType == StorageType.String ? parameter.AsString() : parameter.AsValueString(),
                RawNumber(parameter),
                DataTypeOf(definition),
                parameter.IsReadOnly);
        }
    }

    private static double? RawNumber(Parameter parameter) => parameter.StorageType switch
    {
        StorageType.Double => parameter.AsDouble(),
        StorageType.Integer => parameter.AsInteger(),
        StorageType.ElementId => parameter.AsElementId().Value,
        _ => null,
    };

    private static string? DataTypeOf(Definition definition)
    {
        try
        {
            string typeId = definition.GetDataType().TypeId;
            return string.IsNullOrEmpty(typeId) ? null : typeId;
        }
        catch (Autodesk.Revit.Exceptions.InvalidOperationException)
        {
            return null;
        }
    }
}
