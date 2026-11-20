using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitBimAiAgent.Protocol;

namespace RevitBimAiAgent.Services;

/// <summary>
/// Read-only questions to a model, behind the read tools. Runs on Revit's thread only. Lists are sorted (elements
/// by id, names naturally) and capped (<see cref="RowPage{T}"/>); problems meant for the user are
/// <see cref="InvalidOperationException"/>s.
/// </summary>
public static class ModelQuery
{
    /// <summary>Where an element's level is kept when <see cref="Element.LevelId"/> is not set (columns, stairs, beams, rooms…).</summary>
    private static readonly BuiltInParameter[] LevelParameters =
    [
        BuiltInParameter.SCHEDULE_LEVEL_PARAM,
        BuiltInParameter.FAMILY_BASE_LEVEL_PARAM,
        BuiltInParameter.WALL_BASE_CONSTRAINT,
        BuiltInParameter.STAIRS_BASE_LEVEL_PARAM,
        BuiltInParameter.INSTANCE_REFERENCE_LEVEL_PARAM,
        BuiltInParameter.LEVEL_PARAM,
    ];

    /// <summary>The active document, view, the view's level and the selection count.</summary>
    public static RevitContext ReadContext(UIApplication app)
    {
        UIDocument? uiDocument = app.ActiveUIDocument;
        if (uiDocument is null)
        {
            return new RevitContext(null, null, null, null, 0);
        }

        View view = uiDocument.Document.ActiveView;
        return new RevitContext(
            uiDocument.Document.Title,
            view?.Name,
            view?.ViewType.ToString(),
            view?.GenLevel?.Name,
            uiDocument.Selection.GetElementIds().Count);
    }

    public static RowPage<ElementRow> FindElements(Document doc, FindElementsArgs args)
    {
        Category category = FindCategory(doc, args.Category);
        ParameterCondition? condition = ParameterCondition.From(args.Parameter, args.Op, args.Value);
        ElementId? levelId = args.Level is null ? null : FindLevel(doc, args.Level).Id;
        var valueNumbers = new Dictionary<string, double?>();

        List<Element> inCategory = new FilteredElementCollector(doc).OfCategoryId(category.Id).WhereElementIsNotElementType().ToList();
        string? TypeName(Element e) => (doc.GetElement(e.GetTypeId()) as ElementType)?.Name;
        string? type = args.Type is null ? null : Naming.MatchType(args.Type, inCategory.Select(TypeName).OfType<string>());

        IEnumerable<Element> found = inCategory
            .Where(e => type is null || TypeName(e) == type)
            .Where(e => levelId is null || LevelIdOf(e) == levelId)
            .Where(e => condition is null || Matches(doc, e, condition, valueNumbers))
            .OrderBy(e => e.Id.Value);
        return RowPage<ElementRow>.Of(found, e => Row(doc, e, condition?.Parameter));
    }

    public static IReadOnlyList<ElementParameters> GetParameters(Document doc, GetParametersArgs args)
    {
        if (args.Ids is null || args.Ids.Length == 0)
        {
            throw new InvalidOperationException("Give the ids of the elements to read.");
        }

        if (args.Ids.Length > RowPage<ElementParameters>.MaxRows)
        {
            throw new InvalidOperationException($"Read at most {RowPage<ElementParameters>.MaxRows} elements at a time.");
        }

        var result = new List<ElementParameters>();
        foreach (long id in args.Ids)
        {
            Element? element = doc.GetElement(new ElementId(id));
            if (element is null)
            {
                result.Add(new ElementParameters(id, null, null, new Dictionary<string, string?>(), [], $"No element with id {id}."));
                continue;
            }

            var values = new Dictionary<string, string?>();
            var notFound = new List<string>();
            if (args.Names is { Length: > 0 } names)
            {
                foreach (string name in names)
                {
                    Parameter? parameter = Lookup(doc, element, name);
                    if (parameter is null)
                    {
                        notFound.Add(name);
                    }
                    else
                    {
                        values[name] = TextOf(doc, parameter);
                    }
                }
            }
            else
            {
                foreach ((string name, Parameter parameter) in InstanceParameters(element))
                {
                    values[name] = TextOf(doc, parameter);
                }
            }

            result.Add(new ElementParameters(id, element.Category?.Name, element.Name, values, notFound));
        }

        return result;
    }

    public static RowPage<LevelInfo> ListLevels(Document doc) => RowPage<LevelInfo>.Of(LevelRows(doc));

    public static RowPage<GridInfo> ListGrids(Document doc) => RowPage<GridInfo>.Of(GridRows(doc));

    public static RowPage<TypeInfo> ListTypes(Document doc, CategoryArgs args) => RowPage<TypeInfo>.Of(TypeRows(doc, FindCategory(doc, args.Category)));

    public static RowPage<ViewInfo> ListViews(Document doc, ListViewsArgs args) => RowPage<ViewInfo>.Of(ViewRows(doc, args.ViewType));

    // The rows behind the lists, uncapped (the in-Revit checks' fact snapshots use them too)

    public static IEnumerable<LevelInfo> LevelRows(Document doc) =>
        Levels(doc).Select(level => new LevelInfo(
            level.Id.Value,
            level.Name,
            Mm(level.Elevation),
            UnitFormatUtils.Format(doc.GetUnits(), SpecTypeId.Length, level.Elevation, false)));

    public static IEnumerable<GridInfo> GridRows(Document doc) =>
        new FilteredElementCollector(doc).OfClass(typeof(Grid)).Cast<Grid>()
            .OrderBy(g => g.Name, Naming.Natural).ThenBy(g => g.Id.Value)
            .Select(grid =>
            {
                Curve curve = grid.Curve;
                XYZ start = curve.GetEndPoint(0), end = curve.GetEndPoint(1);
                return new GridInfo(grid.Id.Value, grid.Name, grid.IsCurved, [Mm(start.X), Mm(start.Y)], [Mm(end.X), Mm(end.Y)]);
            });

    public static IEnumerable<TypeInfo> TypeRows(Document doc, Category category)
    {
        Dictionary<ElementId, int> counts = new FilteredElementCollector(doc).OfCategoryId(category.Id).WhereElementIsNotElementType()
            .GroupBy(e => e.GetTypeId())
            .ToDictionary(g => g.Key, g => g.Count());
        return Naming.MostUsedFirst(new FilteredElementCollector(doc).OfCategoryId(category.Id).WhereElementIsElementType()
            .Cast<ElementType>()
            .Select(t => new TypeInfo(t.Id.Value, t.FamilyName, t.Name, counts.GetValueOrDefault(t.Id))));
    }

    public static IEnumerable<ViewInfo> ViewRows(Document doc, string? viewType)
    {
        ElementId active = doc.ActiveView?.Id ?? ElementId.InvalidElementId;
        return new FilteredElementCollector(doc).OfClass(typeof(View)).Cast<View>()
            .Where(v => !v.IsTemplate && v.ViewType is not (ViewType.Internal or ViewType.ProjectBrowser or ViewType.SystemBrowser or ViewType.Undefined))
            .Where(v => viewType is null || Naming.IsViewType(viewType, v.ViewType.ToString()))
            .OrderBy(v => v.ViewType.ToString(), StringComparer.Ordinal).ThenBy(v => v.Name, Naming.Natural).ThenBy(v => v.Id.Value)
            .Select(v => new ViewInfo(v.Id.Value, v.Name, v.ViewType.ToString(), v.GenLevel?.Name, v.Id == active));
    }

    public static RowPage<ElementRow> GetSelection(UIDocument uiDocument)
    {
        Document doc = uiDocument.Document;
        IEnumerable<Element> selected = uiDocument.Selection.GetElementIds().Select(doc.GetElement).OfType<Element>().OrderBy(e => e.Id.Value);
        return RowPage<ElementRow>.Of(selected, e => Row(doc, e, null));
    }

    /// <summary>Model categories that hold no building elements (Revit counts materials and settings as model elements).</summary>
    private static readonly BuiltInCategory[] NotBuildingElements =
    [
        BuiltInCategory.OST_Materials,
        BuiltInCategory.OST_ProjectInformation,
        BuiltInCategory.OST_HVAC_Zones,
        BuiltInCategory.OST_PipeSegments,
    ];

    /// <summary>Element counts per model category (elements that have a category and aren't types; no materials or settings).</summary>
    public static ModelSummary Summary(Document doc)
    {
        var modelCategories = new List<ElementId>();
        foreach (Category category in doc.Settings.Categories)
        {
            if (category.CategoryType == CategoryType.Model && !NotBuildingElements.Contains(category.BuiltInCategory))
            {
                modelCategories.Add(category.Id);
            }
        }

        List<CategoryCount> counts = new FilteredElementCollector(doc).WherePasses(new ElementMulticategoryFilter(modelCategories))
            .WhereElementIsNotElementType()
            .Where(e => e.Category is not null)
            .GroupBy(e => e.Category.Name)
            .Select(g => new CategoryCount(g.Key, g.Count()))
            .OrderByDescending(c => c.Count).ThenBy(c => c.Category, StringComparer.Ordinal)
            .ToList();
        return new ModelSummary(doc.Title, counts.Sum(c => c.Count), counts);
    }

    /// <summary>The level the element sits on: its LevelId, else the first level parameter that is set.</summary>
    public static ElementId LevelIdOf(Element element)
    {
        if (element.LevelId != ElementId.InvalidElementId)
        {
            return element.LevelId;
        }

        foreach (BuiltInParameter id in LevelParameters)
        {
            Parameter? parameter = element.get_Parameter(id);
            if (parameter is { StorageType: StorageType.ElementId } && parameter.AsElementId() is { } level && level != ElementId.InvalidElementId)
            {
                return level;
            }
        }

        return ElementId.InvalidElementId;
    }

    /// <summary>The parameter <paramref name="name"/> means on the element, else on its type (<see cref="ParameterLookup"/> order).</summary>
    public static Parameter? Lookup(Document doc, Element element, string name)
    {
        IReadOnlyList<LookupKey> keys = ParameterLookup.KeysFor(name);
        // On the element, only a parameter it lists (as Properties shows): Revit also answers get_Parameter(FIRE_RATING) on a door
        // instance with a hidden, empty one, which would hide the type's real Fire Rating.
        Parameter? onElement = ParameterLookup.FirstFound(keys, key => Get(element, key) is { } p && Listed(element, p) ? p : null);
        if (onElement is not null)
        {
            return onElement;
        }

        return doc.GetElement(element.GetTypeId()) is ElementType type ? ParameterLookup.FirstFound(keys, key => Get(type, key)) : null;
    }

    /// <summary>The value as Revit shows it: text, a referenced element's name, or the formatted number.</summary>
    public static string? TextOf(Document doc, Parameter parameter) => parameter.StorageType switch
    {
        StorageType.String => parameter.AsString(),
        StorageType.ElementId => parameter.AsElementId() is { } id && id != ElementId.InvalidElementId
            ? doc.GetElement(id)?.Name ?? parameter.AsValueString()
            : null,
        StorageType.Double or StorageType.Integer => parameter.HasValue ? parameter.AsValueString() : null,
        _ => null,
    };

    /// <summary>The number behind a numeric parameter (Revit's internal units), else null.</summary>
    public static double? NumberOf(Parameter parameter) => parameter.HasValue
        ? parameter.StorageType switch
        {
            StorageType.Double => parameter.AsDouble(),
            StorageType.Integer => parameter.AsInteger(),
            _ => null,
        }
        : null;

    /// <summary>The element's parameters (by default only those with a value), by name (the first of duplicate names wins), in Properties order.</summary>
    public static IEnumerable<(string Name, Parameter Parameter)> InstanceParameters(Element element, bool withValueOnly = true)
    {
        var seen = new HashSet<string>();
        foreach (Parameter parameter in element.GetOrderedParameters())
        {
            if ((parameter.HasValue || !withValueOnly) && parameter.Definition?.Name is { } name && seen.Add(name))
            {
                yield return (name, parameter);
            }
        }
    }

    public static Category FindCategory(Document doc, string requested)
    {
        var categories = new List<Category>();
        foreach (Category category in doc.Settings.Categories)
        {
            categories.Add(category);
        }

        string? name = Naming.PickCategory(requested, categories.Select(c => c.Name));
        return name is null
            ? throw new InvalidOperationException($"This model has no category \"{requested}\". Examples: Walls, Doors, Windows, Floors, Rooms, Columns, Structural Columns, Stairs.")
            : categories.First(c => c.Name == name);
    }

    public static Level FindLevel(Document doc, string name)
    {
        List<Level> levels = Levels(doc).ToList();
        return levels.FirstOrDefault(l => string.Equals(l.Name, name.Trim(), StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"This model has no level \"{name}\". Levels: {string.Join(", ", levels.Select(l => l.Name))}.");
    }

    public static ElementRow Row(Document doc, Element element, string? parameterName)
    {
        ElementType? type = doc.GetElement(element.GetTypeId()) as ElementType;
        ElementId levelId = LevelIdOf(element);
        Dictionary<string, string?>? parameters = null;
        if (parameterName is not null)
        {
            Parameter? parameter = Lookup(doc, element, parameterName);
            parameters = new Dictionary<string, string?> { [parameterName] = parameter is null ? null : TextOf(doc, parameter) };
        }

        return new ElementRow(element.Id.Value, element.Category?.Name ?? "", element.Name, type?.FamilyName, type?.Name,
            levelId == ElementId.InvalidElementId ? null : doc.GetElement(levelId)?.Name, parameters);
    }

    public static double Mm(double feet) => Math.Round(UnitUtils.ConvertFromInternalUnits(feet, UnitTypeId.Millimeters), 1);

    private static IEnumerable<Level> Levels(Document doc) =>
        new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>().OrderBy(l => l.Elevation).ThenBy(l => l.Name, Naming.Natural);

    private static bool Matches(Document doc, Element element, ParameterCondition condition, Dictionary<string, double?> valueNumbers)
    {
        Parameter? parameter = Lookup(doc, element, condition.Parameter);
        if (parameter is null)
        {
            return condition.Matches(false, null, null, null);
        }

        double? number = NumberOf(parameter);
        double? valueNumber = null;
        if (number is not null && condition.NeedsNumber)
        {
            ForgeTypeId spec = parameter.Definition.GetDataType();
            string key = spec.TypeId ?? "";
            if (!valueNumbers.TryGetValue(key, out valueNumber))
            {
                valueNumber = ParseValue(doc, spec, condition);
                valueNumbers[key] = valueNumber;
            }
        }

        return condition.Matches(true, TextOf(doc, parameter), number, valueNumber);
    }

    /// <summary>The condition's value in Revit's internal units: "20" in the model's units, or with units ("6 m", "20'").</summary>
    private static double? ParseValue(Document doc, ForgeTypeId spec, ParameterCondition condition)
    {
        if (UnitUtils.IsMeasurableSpec(spec)
            && UnitFormatUtils.TryParse(doc.GetUnits(), spec, condition.Value!, out double value))
        {
            return value;
        }

        return condition.PlainNumber();
    }

    private static bool Listed(Element element, Parameter parameter)
    {
        foreach (Parameter listed in element.Parameters)
        {
            if (listed.Id == parameter.Id)
            {
                return true;
            }
        }

        return false;
    }

    private static Parameter? Get(Element element, LookupKey key) => key.Kind switch
    {
        LookupKind.BuiltIn => Enum.TryParse(key.Value, out BuiltInParameter id) && Enum.IsDefined(id) ? element.get_Parameter(id) : null,
        LookupKind.SharedGuid => element.get_Parameter(Guid.Parse(key.Value)),
        _ => element.LookupParameter(key.Value),
    };
}
