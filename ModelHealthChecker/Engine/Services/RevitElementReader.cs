using Autodesk.Revit.DB;
using ModelHealthChecker.Engine.Models;

namespace ModelHealthChecker.Engine.Services;

/// <summary>Reads elements of the checked categories, and their types, from a Revit document.</summary>
public sealed class RevitElementReader
{
    /// <summary>The categories the snapshot (FactDump) reads: architecture, structure and MEP.</summary>
    public static readonly IReadOnlyList<BuiltInCategory> DefaultCategories = new[]
    {
        BuiltInCategory.OST_Walls,
        BuiltInCategory.OST_Doors,
        BuiltInCategory.OST_Windows,
        BuiltInCategory.OST_Rooms,
        BuiltInCategory.OST_StructuralColumns,
        BuiltInCategory.OST_StructuralFraming,
        BuiltInCategory.OST_StructuralFoundation,
        BuiltInCategory.OST_DuctCurves,
        BuiltInCategory.OST_PipeCurves,
        BuiltInCategory.OST_MechanicalEquipment,
        BuiltInCategory.OST_PlumbingFixtures,
        BuiltInCategory.OST_ElectricalEquipment,
        BuiltInCategory.OST_ElectricalFixtures,
        BuiltInCategory.OST_LightingFixtures,
        BuiltInCategory.OST_LightingDevices,
    };

    /// <summary>
    /// The non-type elements of the categories in the scope, plus every CAD import instance and every
    /// in-place family instance in the scope (built-in checks look at those in any category), and each of
    /// their types once.
    /// </summary>
    /// <param name="only">The parameters to read; null reads every parameter (the FactDump snapshot does).</param>
    public (IReadOnlyList<ElementFacts> Elements, IReadOnlyList<TypeFacts> Types) Read(
        Document doc, IEnumerable<BuiltInCategory> categories, ScanScope? scope = null, IReadOnlyList<ParameterRef>? only = null)
    {
        _onlyKeys = only?.SelectMany(r => r.CandidateKeys()).ToHashSet(StringComparer.Ordinal);
        scope ??= ScanScope.WholeModel;
        if (scope.Kind == ScopeKind.Selection && scope.SelectedIds is not { Count: > 0 })
        {
            return (Array.Empty<ElementFacts>(), Array.Empty<TypeFacts>()); // nothing selected
        }

        List<BuiltInCategory> categoryList = categories.Distinct().ToList();
        IEnumerable<Element> inCategories = categoryList.Count == 0
            ? Enumerable.Empty<Element>()
            : Collector(doc, scope).WherePasses(new ElementMulticategoryFilter(categoryList)).WhereElementIsNotElementType();
        var seen = new HashSet<long>();
        List<Element> elements = inCategories
            .Concat(Collector(doc, scope).OfClass(typeof(ImportInstance)))
            .Concat(InPlaceInstances(doc, scope))
            .Where(e => seen.Add(e.Id.Value))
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

    /// <summary>The element ids a scope covers, in any category (used to keep only the warnings in scope).</summary>
    public static ISet<long>? ScopeIds(Document doc, ScanScope scope) => scope.Kind switch
    {
        ScopeKind.Model => null,
        ScopeKind.Selection => (scope.SelectedIds ?? Array.Empty<long>()).ToHashSet(),
        _ => Collector(doc, scope).WhereElementIsNotElementType().ToElementIds().Select(id => id.Value).ToHashSet(),
    };

    /// <summary>
    /// A collector limited to the scope: the whole model, the view's visible elements, or the selection.
    /// (An empty selection never gets here: Revit refuses a collector over an empty id list.)
    /// </summary>
    private static FilteredElementCollector Collector(Document doc, ScanScope scope) => scope.Kind switch
    {
        ScopeKind.ActiveView => new FilteredElementCollector(doc, new ElementId(scope.ViewId!.Value)),
        ScopeKind.Selection => new FilteredElementCollector(doc, scope.SelectedIds!.Select(id => new ElementId(id)).ToList()),
        _ => new FilteredElementCollector(doc),
    };

    /// <summary>Instances of in-place families: find the (few) in-place families first, then their instances.</summary>
    private static IEnumerable<Element> InPlaceInstances(Document doc, ScanScope scope)
    {
        IEnumerable<ElementId> symbols = new FilteredElementCollector(doc).OfClass(typeof(Family)).Cast<Family>()
            .Where(f => f.IsInPlace)
            .SelectMany(f => f.GetFamilySymbolIds());
        foreach (ElementId symbol in symbols)
        {
            foreach (Element instance in Collector(doc, scope).WherePasses(new FamilyInstanceFilter(doc, symbol)))
            {
                yield return instance;
            }
        }
    }

    private ElementFacts ToFacts(Document doc, Element element, Element? type)
    {
        bool isInPlace = element is FamilyInstance instance && instance.Symbol?.Family?.IsInPlace == true;
        string? levelName = element.LevelId != ElementId.InvalidElementId ? doc.GetElement(element.LevelId)?.Name : null;
        string? importKind = element is ImportInstance import ? (import.IsLinked ? "linked" : "imported") : null;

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
            ReadParameters(element).ToList(),
            HasLocation: element.Location is not null,
            ImportKind: importKind,
            OpenEnds: OpenEndsOf(element),
            OnCircuit: OnCircuitOf(element));
    }

    /// <summary>Ducts and pipes: how many of their connectors are connected to nothing.</summary>
    private static int? OpenEndsOf(Element element) =>
        element is MEPCurve curve && curve.ConnectorManager is { } connectors
            ? connectors.UnusedConnectors.Size
            : null;

    /// <summary>
    /// Elements with an electrical connector (devices, fixtures, equipment): whether any electrical system
    /// (circuit) includes them. Elements without one can't be circuited, so they get null, not false.
    /// </summary>
    private static bool? OnCircuitOf(Element element)
    {
        if (element is not FamilyInstance { MEPModel: { } model } || model.ConnectorManager is not { } connectors)
        {
            return null;
        }

        bool hasElectrical = connectors.Connectors.Cast<Connector>().Any(c => c.Domain == Domain.DomainElectrical);
        return hasElectrical ? model.GetElectricalSystems().Count > 0 : null;
    }

    private HashSet<string>? _onlyKeys;

    /// <summary>
    /// Every parameter the element lists, or only those whose key a rule asks for. It always walks the
    /// element's own parameter list: asking Revit for one parameter by id (get_Parameter) also returns
    /// hidden, empty ones the element doesn't list (Step 7 finding: columns whose material is on the type
    /// looked like they had an empty material of their own).
    /// </summary>
    private IEnumerable<ParameterFact> ReadParameters(Element element)
    {
        foreach (Parameter parameter in element.Parameters)
        {
            Definition definition = parameter.Definition;
            string? builtIn = (definition as InternalDefinition)?.BuiltInParameter.ToString();
            Guid? shared = parameter.IsShared ? parameter.GUID : null;
            string key = ParameterKey.For(builtIn, shared, definition.Name);
            if (_onlyKeys is not null && !_onlyKeys.Contains(key))
            {
                continue; // reading the value (AsValueString, spec) is the costly part; skip what no rule needs
            }

            yield return new ParameterFact(
                definition.Name,
                key,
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
