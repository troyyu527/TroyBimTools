using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;
using RevitBimAiAgent.Protocol;

namespace RevitBimAiAgent.Services;

/// <summary>
/// Applies a <see cref="ChangePlan"/> as one undo step named after the plan: a <c>TransactionGroup</c> holding one
/// Transaction with a <c>SubTransaction</c> per item (a refused item rolls back alone, Revit regenerates once). If
/// Revit refuses that commit (an error only regeneration finds), each item gets its own Transaction instead, so the
/// failing ones are found and rolled back alone. Every <c>Set</c> result is checked; warnings are collected, never
/// shown as dialogs. Revit's thread only.
/// </summary>
public static class ChangePlanApplier
{
    public static PlanState Apply(Document doc, ChangePlan plan)
    {
        using var group = new TransactionGroup(doc, plan.Title);
        group.Start();
        Outcome outcome = OneTransaction(doc, plan) ?? PerItem(doc, plan);
        if (outcome.Done == 0)
        {
            group.RollBack();
            return new PlanState(plan.Id, PlanStatus.Failed, $"Nothing was changed. {Problems(outcome)}".Trim());
        }

        group.Assimilate();
        string what = outcome.Done == plan.Items.Count ? $"Applied \"{plan.Title}\"" : $"Applied {outcome.Done} of {plan.Items.Count} items of \"{plan.Title}\"";
        string message = $"{what} (one undo step).{(outcome.Failures.Count > 0 ? " " + Problems(outcome) : "")}" +
                         (outcome.Warnings.Count > 0 ? $" Revit warned: {string.Join("; ", outcome.Warnings.Distinct().Take(3))}." : "");
        return new PlanState(plan.Id, outcome.Failures.Count == 0 ? PlanStatus.Applied : PlanStatus.Failed, message, outcome.Created);
    }

    private sealed record Outcome(int Done, List<string> Failures, List<string> Warnings, List<long> Created);

    private static string Problems(Outcome outcome) =>
        outcome.Failures.Count == 0 ? ""
        : $"Not done: {string.Join("; ", outcome.Failures.Take(5))}{(outcome.Failures.Count > 5 ? $"; and {outcome.Failures.Count - 5} more" : "")}.";

    /// <summary>One transaction, a SubTransaction per item; null when Revit refuses the commit.</summary>
    private static Outcome? OneTransaction(Document doc, ChangePlan plan)
    {
        var outcome = new Outcome(0, [], [], []);
        var failures = new CollectFailures();
        using var transaction = Start(doc, plan.Title, failures);
        int done = 0;
        foreach (PlanItem item in plan.Items)
        {
            using var sub = new SubTransaction(doc);
            sub.Start();
            string? problem = Run(doc, item, outcome.Created);
            if (problem is null)
            {
                sub.Commit();
                done++;
            }
            else
            {
                sub.RollBack();
                outcome.Failures.Add($"{item.Label}: {problem}");
            }
        }

        if (done == 0)
        {
            transaction.RollBack();
            return outcome;
        }

        if (transaction.Commit() != TransactionStatus.Committed)
        {
            return null;
        }

        outcome.Warnings.AddRange(failures.Warnings);
        return outcome with { Done = done };
    }

    /// <summary>The fallback: a Transaction per item.</summary>
    private static Outcome PerItem(Document doc, ChangePlan plan)
    {
        var outcome = new Outcome(0, [], [], []);
        int done = 0;
        foreach (PlanItem item in plan.Items)
        {
            var failures = new CollectFailures();
            using var transaction = Start(doc, item.Label, failures);
            var created = new List<long>();
            string? problem = Run(doc, item, created);
            if (problem is not null)
            {
                transaction.RollBack();
                outcome.Failures.Add($"{item.Label}: {problem}");
                continue;
            }

            if (transaction.Commit() != TransactionStatus.Committed)
            {
                outcome.Failures.Add($"{item.Label}: {failures.Error ?? "Revit refused it"}");
                continue;
            }

            outcome.Warnings.AddRange(failures.Warnings);
            outcome.Created.AddRange(created);
            done++;
        }

        return outcome with { Done = done };
    }

    private static Transaction Start(Document doc, string name, CollectFailures failures)
    {
        var transaction = new Transaction(doc, name);
        transaction.SetFailureHandlingOptions(transaction.GetFailureHandlingOptions().SetFailuresPreprocessor(failures).SetClearAfterRollback(true));
        transaction.Start();
        return transaction;
    }

    /// <summary>Carries out one item; returns why it can't, or null.</summary>
    private static string? Run(Document doc, PlanItem item, List<long> created)
    {
        try
        {
            return item.Action switch
            {
                PlanActions.SetParameter => SetParameter(doc, item),
                PlanActions.CreateColumn => Column(doc, item, created),
                PlanActions.CreateWall => Wall(doc, item, created),
                PlanActions.CreateLevel => NewLevel(doc, item, created),
                _ => $"unknown action {item.Action}",
            };
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException ex)
        {
            return ex.Message;
        }
        catch (InvalidOperationException ex)
        {
            return ex.Message;
        }
    }

    private static string? SetParameter(Document doc, PlanItem item)
    {
        Element? element = doc.GetElement(new ElementId(item.ElementId!.Value));
        if (element is null)
        {
            return "not in the model any more";
        }

        Parameter? parameter = ModelQuery.Lookup(doc, element, item.Parameter!);
        if (parameter is null || parameter.IsReadOnly)
        {
            return parameter is null ? "the parameter is gone" : "read-only";
        }

        // Someone may have changed it since the preview; writing would silently overwrite their edit
        string? now = ModelQuery.TextOf(doc, parameter);
        if (!string.Equals(now ?? "", item.Before ?? "", StringComparison.Ordinal))
        {
            return $"changed since the preview (was {item.Before ?? "empty"}, now {now ?? "empty"}); ask again";
        }

        PlanValue value = item.Value!;
        bool set = parameter.StorageType switch
        {
            StorageType.String => parameter.Set(value.Text ?? ""),
            StorageType.Double when value.Internal is { } number => parameter.Set(number),
            StorageType.Integer when value.Integer is { } whole => parameter.Set(whole),
            _ => false,
        };
        return set ? null : $"Revit refused the value {item.After}";
    }

    private static string? Column(Document doc, PlanItem item, List<long> created)
    {
        if (doc.GetElement(new ElementId(item.TypeId!.Value)) is not FamilySymbol symbol)
        {
            return "the column type is gone";
        }

        if (doc.GetElement(new ElementId(item.LevelId!.Value)) is not Level baseLevel || doc.GetElement(new ElementId(item.TopLevelId!.Value)) is not Level topLevel)
        {
            return "a level is gone";
        }

        if (!symbol.IsActive)
        {
            symbol.Activate();
        }

        bool structural = symbol.Category?.BuiltInCategory == BuiltInCategory.OST_StructuralColumns;
        XYZ point = Point(item.StartMm!, baseLevel.ProjectElevation);
        FamilyInstance column = doc.Create.NewFamilyInstance(point, symbol, baseLevel, structural ? StructuralType.Column : StructuralType.NonStructural);
        created.Add(column.Id.Value);
        return Set(column, BuiltInParameter.FAMILY_BASE_LEVEL_OFFSET_PARAM, 0.0)
               ?? Set(column, BuiltInParameter.FAMILY_TOP_LEVEL_PARAM, topLevel.Id)
               ?? Set(column, BuiltInParameter.FAMILY_TOP_LEVEL_OFFSET_PARAM, 0.0);
    }

    private static string? Wall(Document doc, PlanItem item, List<long> created)
    {
        if (doc.GetElement(new ElementId(item.LevelId!.Value)) is not Level level)
        {
            return "the level is gone";
        }

        double z = level.ProjectElevation;
        Line line = Line.CreateBound(Point(item.StartMm!, z), Point(item.EndMm!, z));
        double height = UnitUtils.ConvertToInternalUnits(item.HeightMm!.Value, UnitTypeId.Millimeters);
        Wall wall = Autodesk.Revit.DB.Wall.Create(doc, line, new ElementId(item.TypeId!.Value), level.Id, height, 0, false, false);
        created.Add(wall.Id.Value);
        return item.TopLevelId is { } top ? Set(wall, BuiltInParameter.WALL_HEIGHT_TYPE, new ElementId(top)) : null;
    }

    private static string? NewLevel(Document doc, PlanItem item, List<long> created)
    {
        Level level = Level.Create(doc, UnitUtils.ConvertToInternalUnits(item.ElevationMm!.Value, UnitTypeId.Millimeters));
        level.Name = item.Name!;
        created.Add(level.Id.Value);
        return null;
    }

    private static XYZ Point(double[] mm, double z) =>
        new(UnitUtils.ConvertToInternalUnits(mm[0], UnitTypeId.Millimeters), UnitUtils.ConvertToInternalUnits(mm[1], UnitTypeId.Millimeters), z);

    private static string? Set(Element element, BuiltInParameter id, object value)
    {
        Parameter? parameter = element.get_Parameter(id);
        if (parameter is null)
        {
            return $"it has no {id}";
        }

        bool set = value switch
        {
            double number => parameter.Set(number),
            ElementId elementId => parameter.Set(elementId),
            _ => false,
        };
        return set ? null : $"Revit refused {id}";
    }

    /// <summary>Warnings are kept and deleted (no dialog); an error rolls the transaction back and is kept.</summary>
    private sealed class CollectFailures : IFailuresPreprocessor
    {
        public List<string> Warnings { get; } = [];

        public string? Error { get; private set; }

        public FailureProcessingResult PreprocessFailures(FailuresAccessor failuresAccessor)
        {
            bool error = false;
            foreach (FailureMessageAccessor failure in failuresAccessor.GetFailureMessages())
            {
                if (failure.GetSeverity() == FailureSeverity.Warning)
                {
                    Warnings.Add(failure.GetDescriptionText());
                    failuresAccessor.DeleteWarning(failure);
                }
                else
                {
                    Error ??= failure.GetDescriptionText();
                    error = true;
                }
            }

            return error ? FailureProcessingResult.ProceedWithRollBack : FailureProcessingResult.Continue;
        }
    }
}
