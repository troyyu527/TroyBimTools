using System.Diagnostics;
using Autodesk.Revit.DB;
using ParameterSyncPro.Models;

namespace ParameterSyncPro.Services;

/// <summary>
/// Applies a SyncPlan (F6) as one undo step "Parameter Sync". Fast path: one Transaction with a
/// SubTransaction per element or type, so a refused value rolls back only its target and Revit regenerates
/// once. If that commit is refused (an error only regeneration finds), it falls back to one Transaction per
/// target inside a TransactionGroup, so the failing target is found and rolled back alone. Every <c>Set</c>
/// result is checked (most failures return false instead of throwing). Never creates or deletes elements (F8).
/// </summary>
public sealed class RevitParameterWriter
{
    public const string UndoName = "Parameter Sync";

    public SyncResult Apply(Document doc, SyncPlan plan)
    {
        var watch = Stopwatch.StartNew();
        SyncResult? fast = TryOneTransaction(doc, plan);
        long fastMs = watch.ElapsedMilliseconds;
        SyncResult result = fast ?? PerTargetTransactions(doc, plan) with
        {
            Detail = $"one transaction refused after {fastMs} ms; per target: {watch.ElapsedMilliseconds - fastMs} ms",
        };
        return result with { DurationMs = watch.ElapsedMilliseconds };
    }

    /// <summary>One transaction, a SubTransaction per target; null if Revit refuses the commit.</summary>
    private static SyncResult? TryOneTransaction(Document doc, SyncPlan plan)
    {
        var failures = new List<SyncFailure>();
        int values = 0, targets = 0;
        var preprocessor = new WarningCounter();
        var watch = Stopwatch.StartNew();
        using var transaction = new Transaction(doc, UndoName);
        transaction.SetFailureHandlingOptions(transaction.GetFailureHandlingOptions()
            .SetFailuresPreprocessor(preprocessor).SetClearAfterRollback(true));
        transaction.Start();

        foreach (SyncTarget target in plan.Targets)
        {
            string? problem = Prepare(doc, target, out Element? element);
            if (problem is null)
            {
                using var sub = new SubTransaction(doc);
                sub.Start();
                problem = SetAll(doc, element!, target);
                if (problem is null)
                {
                    sub.Commit();
                    values += target.Values.Count;
                    targets++;
                    continue;
                }

                sub.RollBack();
            }

            failures.Add(new SyncFailure(target.Label, problem));
        }

        if (targets == 0)
        {
            transaction.RollBack();
            return new SyncResult(0, 0, failures, 0, 0);
        }

        long setMs = watch.ElapsedMilliseconds;
        bool committed = transaction.Commit() == TransactionStatus.Committed;
        return committed
            ? new SyncResult(values, targets, failures, preprocessor.Warnings, 0)
            {
                Detail = $"one transaction: set {setMs} ms, commit {watch.ElapsedMilliseconds - setMs} ms",
            }
            : null;
    }

    /// <summary>The fallback: one Transaction per target in a group, assimilated into one undo step.</summary>
    private static SyncResult PerTargetTransactions(Document doc, SyncPlan plan)
    {
        var failures = new List<SyncFailure>();
        int values = 0, targets = 0, warnings = 0;

        using var group = new TransactionGroup(doc, UndoName);
        group.Start();
        foreach (SyncTarget target in plan.Targets)
        {
            if (Prepare(doc, target, out Element? element) is { } missing)
            {
                failures.Add(new SyncFailure(target.Label, missing));
                continue;
            }

            var preprocessor = new WarningCounter();
            using var transaction = new Transaction(doc, target.Label);
            FailureHandlingOptions options = transaction.GetFailureHandlingOptions();
            transaction.SetFailureHandlingOptions(options.SetFailuresPreprocessor(preprocessor).SetClearAfterRollback(true));
            transaction.Start();

            string? problem = SetAll(doc, element!, target);
            if (problem is not null)
            {
                transaction.RollBack();
                failures.Add(new SyncFailure(target.Label, problem));
                continue;
            }

            TransactionStatus status = transaction.Commit();
            warnings += preprocessor.Warnings;
            if (status != TransactionStatus.Committed)
            {
                failures.Add(new SyncFailure(target.Label, preprocessor.Error ?? $"Revit did not commit ({status})"));
                continue;
            }

            values += target.Values.Count;
            targets++;
        }

        if (targets > 0)
        {
            group.Assimilate(); // one undo step for the whole sync
        }
        else
        {
            group.RollBack();
        }

        return new SyncResult(values, targets, failures, warnings, 0);
    }

    /// <summary>Finds the target's element or type; returns why it can't be changed, or null.</summary>
    private static string? Prepare(Document doc, SyncTarget target, out Element? element)
    {
        element = target.UniqueId is not null ? doc.GetElement(target.UniqueId)
            : target.TypeId is { } typeId ? doc.GetElement(new ElementId(typeId)) : null;
        if (element is null)
        {
            return "Not in the model any more";
        }

        return OwnedByOthers(doc, element) is { } owner ? $"Borrowed by {owner} (worksharing)" : null;
    }

    /// <summary>Sets every value of the target; returns why it can't, or null when all were set.</summary>
    private static string? SetAll(Document doc, Element element, SyncTarget target)
    {
        var parameters = new Dictionary<string, Parameter>();
        foreach (Parameter p in element.Parameters)
        {
            parameters.TryAdd(RevitModelReader.KeyOf(p), p);
        }

        Units units = doc.GetUnits();
        foreach (SyncValue change in target.Values)
        {
            if (!parameters.TryGetValue(change.Parameter.Key, out Parameter? parameter))
            {
                return $"{change.Parameter.Name}: the parameter isn't on this {(target.TypeId is null ? "element" : "type")}";
            }

            if (parameter.IsReadOnly)
            {
                return $"{change.Parameter.Name}: read-only";
            }

            // The value must still be what the preview showed; otherwise someone changed it after the import,
            // and writing would silently overwrite their edit.
            if (change.Expected is { } expected)
            {
                CellValue now = RevitModelReader.CurrentValue(units, parameter, change.Parameter);
                if (!ValueParser.Same(now, expected))
                {
                    return $"{change.Parameter.Name}: changed in Revit since the preview (was \"{ValueParser.Show(expected)}\", " +
                           $"now \"{ValueParser.Show(now)}\"); import again";
                }
            }

            bool set;
            try
            {
                set = parameter.StorageType switch
                {
                    StorageType.String => parameter.Set(change.Value.Text ?? ""),
                    StorageType.Double => parameter.Set(ToInternal(units, change.Parameter, change.Value.Number!.Value)),
                    StorageType.Integer when change.Value.Text is "Yes" or "No" => parameter.Set(change.Value.Text == "Yes" ? 1 : 0),
                    StorageType.Integer => parameter.Set((int)Math.Round(change.Value.Number!.Value)),
                    _ => false,
                };
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException ex)
            {
                return $"{change.Parameter.Name}: {ex.Message}";
            }

            if (!set)
            {
                return $"{change.Parameter.Name}: Revit refused the value \"{ValueParser.Show(change.Value)}\"";
            }
        }

        return null;
    }

    /// <summary>Display number → Revit's internal units, with the same unit the export wrote in.</summary>
    private static double ToInternal(Units units, ParameterInfo parameter, double value) =>
        RevitModelReader.NumericUnit(units, parameter) is { } unit ? UnitUtils.ConvertToInternalUnits(value, unit) : value;

    private static string? OwnedByOthers(Document doc, Element element)
    {
        if (!doc.IsWorkshared)
        {
            return null;
        }

        CheckoutStatus status = WorksharingUtils.GetCheckoutStatus(doc, element.Id, out string owner);
        return status == CheckoutStatus.OwnedByOtherUser ? owner : null;
    }

    /// <summary>
    /// Lets warnings through without a dialog (they are counted and reported; e.g. a duplicate Mark), and
    /// rolls back on errors, keeping the first message.
    /// </summary>
    private sealed class WarningCounter : IFailuresPreprocessor
    {
        public int Warnings { get; private set; }
        public string? Error { get; private set; }

        public FailureProcessingResult PreprocessFailures(FailuresAccessor failures)
        {
            foreach (FailureMessageAccessor message in failures.GetFailureMessages())
            {
                if (message.GetSeverity() == FailureSeverity.Warning)
                {
                    Warnings++;
                    failures.DeleteWarning(message);
                }
                else
                {
                    Error ??= message.GetDescriptionText();
                }
            }

            return Error is null ? FailureProcessingResult.Continue : FailureProcessingResult.ProceedWithRollBack;
        }
    }
}
