using System.Globalization;
using RevitBimAiAgent.Protocol;
using TroyBimTools.Common.Parameters;

namespace RevitBimAiAgent.Models;

/// <summary>
/// Turns a change tool's arguments into a <see cref="ChangePlan"/> (F4, F5): grids, levels, types and units are
/// resolved here in code, never by the model. Pure over <see cref="IPlanModel"/>, so it is tested on the snapshots.
/// Nothing is changed; problems meant for the user are <see cref="InvalidOperationException"/>s.
/// </summary>
public static class ChangePlanBuilder
{
    /// <summary>The categories a column type may come from.</summary>
    public static readonly string[] ColumnCategories = ["Structural Columns", "Columns"];

    public static ChangePlan SetParameter(string id, SetParameterArgs args, IPlanModel model)
    {
        string parameter = Required(args.Parameter, "the parameter's name");
        string value = args.Value ?? throw new InvalidOperationException("Give the new value.");
        long[] ids = args.Ids is { Length: > 0 } given ? given.Distinct().ToArray() : model.Selection.ToArray();
        if (ids.Length == 0)
        {
            throw new InvalidOperationException("Nothing is selected and no element ids were given. Ask the user to select the elements, or find them first.");
        }

        var items = new List<PlanItem>();
        var warnings = new List<string>();
        var skipped = new List<string>();
        var typesDone = new HashSet<long>();
        int unchanged = 0, affected = 0;
        foreach (long elementId in ids)
        {
            string? element = model.ElementName(elementId);
            if (element is null)
            {
                skipped.Add($"{elementId}: no such element");
                continue;
            }

            PlanTarget? target = model.Target(elementId, parameter);
            string? problem = target switch
            {
                null => "doesn't have it",
                { IsReadOnly: true } => "it is read-only",
                { StorageType: "ElementId" } => "it refers to another element and can't be set as a value",
                _ => null,
            };
            if (problem is not null)
            {
                skipped.Add($"{element}: {problem}");
                continue;
            }

            if (target!.TypeId is { } typeId && !typesDone.Add(typeId))
            {
                continue; // this type is in the plan already
            }

            (PlanValue planValue, string after) = Parse(target, value, model);
            if (string.Equals(target.Before ?? "", after, StringComparison.Ordinal))
            {
                unchanged += target.TypeId is null ? 1 : target.TypeInstances;
                continue;
            }

            string before = target.Before ?? "(empty)";
            if (target.TypeId is { } type)
            {
                affected += target.TypeInstances;
                items.Add(new PlanItem(PlanActions.SetParameter,
                    $"Type {target.TypeName} ({target.TypeInstances} elements): {target.Parameter} {before} → {Shown(after)}",
                    ElementId: type, Parameter: target.Parameter, Before: target.Before, After: after, Value: planValue));
                warnings.Add($"{target.Parameter} is a type parameter: the change applies to every element of type {target.TypeName} ({target.TypeInstances}).");
            }
            else
            {
                affected++;
                items.Add(new PlanItem(PlanActions.SetParameter, $"{element}: {target.Parameter} {before} → {Shown(after)}",
                    ElementId: elementId, Parameter: target.Parameter, Before: target.Before, After: after, Value: planValue));
            }
        }

        if (skipped.Count > 0)
        {
            warnings.Add($"Left out {skipped.Count}: {string.Join("; ", skipped.Take(5))}{(skipped.Count > 5 ? "; …" : "")}.");
        }

        if (unchanged > 0)
        {
            warnings.Add($"{unchanged} already {(unchanged == 1 ? "has" : "have")} this value.");
        }

        if (items.Count == 0)
        {
            throw new InvalidOperationException($"Nothing to change: {string.Join(" ", warnings)}");
        }

        int targets = items.Count;
        string noun = items.All(i => i.Label.StartsWith("Type ", StringComparison.Ordinal)) ? Plural(targets, "type") : Plural(targets, "element");
        return Checked(new ChangePlan(id, $"Set {parameter} on {targets} {noun}", items, affected, warnings));
    }

    public static ChangePlan Columns(string id, CreateColumnsArgs args, IPlanModel model)
    {
        TypeInfo type = FindType(args.Type, ColumnCategories, model, "column");
        LevelInfo baseLevel = GridMath.FindLevel(Required(args.BaseLevel, "the base level"), model.Levels);
        LevelInfo topLevel = args.TopLevel is { Length: > 0 } top ? GridMath.FindLevel(top, model.Levels)
            : LevelAbove(baseLevel, model.Levels) ?? throw new InvalidOperationException($"No level is above {baseLevel.Name}; say which level the columns reach.");
        if (topLevel.ElevationMm <= baseLevel.ElevationMm)
        {
            throw new InvalidOperationException($"The top level {topLevel.Name} isn't above the base level {baseLevel.Name}.");
        }

        GridPoints points = GridMath.Resolve(Required(args.At, "the grid intersections"), model.Grids);
        CheckCount(points.Points.Count, "columns");
        var items = points.Points.Select(p => new PlanItem(PlanActions.CreateColumn, $"{p.Name}: {type.Name}, {baseLevel.Name} → {topLevel.Name}",
            TypeId: type.Id, LevelId: baseLevel.Id, TopLevelId: topLevel.Id, StartMm: [p.XMm, p.YMm])).ToList();
        return Checked(new ChangePlan(id, $"{items.Count} {Plural(items.Count, "column")} {type.Name}", items, items.Count, points.Notes));
    }

    public static ChangePlan Walls(string id, CreateWallsArgs args, IPlanModel model)
    {
        TypeInfo type = FindType(args.Type, ["Walls"], model, "wall");
        LevelInfo level = GridMath.FindLevel(Required(args.Level, "the level"), model.Levels);
        LevelInfo? topLevel = null;
        double heightMm;
        if (args.Height is { Length: > 0 } height)
        {
            heightMm = Lengths.ParseMm(height, model.LengthUnit, "the wall height");
            if (heightMm <= 0)
            {
                throw new InvalidOperationException("The wall height must be more than 0.");
            }
        }
        else
        {
            topLevel = LevelAbove(level, model.Levels) ?? throw new InvalidOperationException($"No level is above {level.Name}; give the wall height.");
            heightMm = topLevel.ElevationMm - level.ElevationMm;
        }

        IReadOnlyList<(GridPoint From, GridPoint To)> runs = GridMath.Runs(Required(args.Between, "where the walls run"), model.Grids);
        CheckCount(runs.Count, "walls");
        string reach = topLevel is null ? $"{model.ShowLength(heightMm)} high" : $"up to {topLevel.Name}";
        var items = runs.Select(r => new PlanItem(PlanActions.CreateWall,
            $"{r.From.Name} to {r.To.Name}: {type.Name}, {model.ShowLength(Length(r.From, r.To))} long, on {level.Name}, {reach}",
            TypeId: type.Id, LevelId: level.Id, TopLevelId: topLevel?.Id, StartMm: [r.From.XMm, r.From.YMm], EndMm: [r.To.XMm, r.To.YMm],
            HeightMm: Math.Round(heightMm, 1))).ToList();
        return Checked(new ChangePlan(id, $"{items.Count} {Plural(items.Count, "wall")} {type.Name}", items, items.Count, []));
    }

    public static ChangePlan Level(string id, CreateLevelArgs args, IPlanModel model)
    {
        string name = Required(args.Name, "the level's name").Trim();
        if (model.Levels.FirstOrDefault(l => string.Equals(l.Name, name, StringComparison.OrdinalIgnoreCase)) is { } existing)
        {
            throw new InvalidOperationException($"A level named {existing.Name} exists already (elevation {existing.Elevation}).");
        }

        double elevationMm = Lengths.ParseMm(Required(args.Elevation, "the level's elevation"), model.LengthUnit, "the level's elevation");
        var warnings = new List<string>();
        if (model.Levels.FirstOrDefault(l => Math.Abs(l.ElevationMm - elevationMm) < 1) is { } same)
        {
            warnings.Add($"Level {same.Name} is at the same elevation.");
        }

        string shown = model.ShowLength(elevationMm);
        return Checked(new ChangePlan(id, $"Level {name}",
            [new PlanItem(PlanActions.CreateLevel, $"Level {name} at {shown}", ElevationMm: Math.Round(elevationMm, 1), Name: name)], 1, warnings));
    }

    /// <summary>How the preview names an element: "Door S10" with a Mark, else "Wall 341552" (its id).</summary>
    public static string ElementLabel(string? category, string? mark, long id)
    {
        string noun = category switch
        {
            null or "" => "Element",
            "Stairs" => "Stair",
            "Families" => "Family",
            _ when category.EndsWith("ies", StringComparison.Ordinal) => category[..^3] + "y",
            _ when category.EndsWith('s') && !category.EndsWith("ss", StringComparison.Ordinal) => category[..^1],
            _ => category,
        };
        return string.IsNullOrWhiteSpace(mark) ? $"{noun} {id}" : $"{noun} {mark.Trim()}";
    }

    /// <summary>What the change tool tells the model or MCP client.</summary>
    public static PlanProposal Proposal(ChangePlan plan)
    {
        const int Shown = 10;
        var preview = plan.Items.Take(Shown).Select(i => i.Label).ToList();
        if (plan.Items.Count > Shown)
        {
            preview.Add($"… and {plan.Items.Count - Shown} more");
        }

        return new PlanProposal(plan.Id, plan.Title, plan.Items.Count, plan.Affected, preview, plan.Warnings, PlanStatus.Waiting, PlanProposal.WaitsForApply);
    }

    private static (PlanValue Value, string After) Parse(PlanTarget target, string text, IPlanModel model)
    {
        switch (target.StorageType)
        {
            case "String":
                return (new PlanValue(Text: text), text);

            case "Integer":
                ParseResult parsed = ValueParser.Parse(CellValue.Of(text), "Integer", target.IsYesNo, CultureInfo.CurrentCulture);
                if (!parsed.IsValid)
                {
                    throw new InvalidOperationException($"{target.Parameter}: {parsed.Error}.");
                }

                return target.IsYesNo
                    ? (new PlanValue(Integer: parsed.Value!.Text == "Yes" ? 1 : 0), parsed.Value!.Text!)
                    : (new PlanValue(Integer: (int)parsed.Value!.Number!.Value), parsed.Value!.Number!.Value.ToString(CultureInfo.InvariantCulture));

            case "Double":
                (double Internal, string Shown)? number = model.ParseNumber(target.SpecTypeId, text);
                return number is { } n
                    ? (new PlanValue(Internal: n.Internal), n.Shown)
                    : throw new InvalidOperationException($"\"{text}\" isn't a value for {target.Parameter} (now {target.Before ?? "empty"}); give a number, with its unit if it has one.");

            default:
                throw new InvalidOperationException($"{target.Parameter} can't be set as a value.");
        }
    }

    /// <summary>A type by name across <paramref name="categories"/>: its exact name or a part only one type contains (<see cref="Naming.MatchType"/>).</summary>
    private static TypeInfo FindType(string? requested, string[] categories, IPlanModel model, string what)
    {
        string wanted = Required(requested, $"the {what} type");
        var types = categories.SelectMany(c => model.Types(c).Select(t => (Category: c, Type: t))).ToList();
        if (types.Count == 0)
        {
            throw new InvalidOperationException($"The model has no {what} types loaded.");
        }

        string name = Naming.MatchType(wanted, types.Select(t => t.Type.Name));
        var same = types.Where(t => t.Type.Name == name).ToList();
        if (same.Count > 1)
        {
            throw new InvalidOperationException(
                $"{same.Count} {what} types are named {name}: {string.Join(", ", same.Select(t => $"{t.Type.Family} ({t.Category})"))}. Ask the user which family they mean.");
        }

        return same[0].Type;
    }

    private static LevelInfo? LevelAbove(LevelInfo level, IReadOnlyList<LevelInfo> levels) =>
        levels.Where(l => l.ElevationMm > level.ElevationMm + 1).OrderBy(l => l.ElevationMm).FirstOrDefault();

    private static void CheckCount(int count, string what)
    {
        if (count > ChangePlan.MaxElements)
        {
            throw new InvalidOperationException($"That is {count} {what}; a plan creates or changes at most {ChangePlan.MaxElements}. Split the request.");
        }
    }

    private static ChangePlan Checked(ChangePlan plan)
    {
        CheckCount(plan.Affected, "elements");
        return plan;
    }

    private static string Required(string? value, string what) =>
        string.IsNullOrWhiteSpace(value) ? throw new InvalidOperationException($"Give {what}.") : value;

    private static double Length(GridPoint a, GridPoint b) => Math.Sqrt(Math.Pow(b.XMm - a.XMm, 2) + Math.Pow(b.YMm - a.YMm, 2));

    private static string Shown(string after) => after.Length == 0 ? "(empty)" : after;

    private static string Plural(int count, string noun) => count == 1 ? noun : noun + "s";
}
