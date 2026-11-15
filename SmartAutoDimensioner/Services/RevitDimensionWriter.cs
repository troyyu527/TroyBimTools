using Autodesk.Revit.DB;
using SmartAutoDimensioner.Models;

namespace SmartAutoDimensioner.Services;

/// <summary>
/// Creates the planned strings in a plan view (F7): one TransactionGroup, assimilated, so the user undoes the
/// whole run in one step; inside it each string has its own Transaction, so Revit checks each one on commit
/// and a string it refuses (an exception, or an error such as "references have become invalid") rolls back
/// alone. An openings string is then retried without the wall's end faces (some wall ends, e.g. of layered
/// exterior walls, can't be dimensioned to); otherwise it is reported with Revit's message. Each kept
/// dimension's segments are read back after its commit (N2).
/// </summary>
public sealed class RevitDimensionWriter
{
    public const string UndoName = "Smart Auto-Dimension";
    private const double MmPerFoot = 304.8;

    private readonly ReferenceFinder _finder;

    public RevitDimensionWriter(ReferenceFinder finder) => _finder = finder;

    /// <summary>Creates the strings in the view; dimensionTypeId null uses the project's default linear type.</summary>
    public (IReadOnlyList<CreatedDimension> Created, IReadOnlyList<FailedString> Failed) Write(Document doc, ViewPlan view,
        IReadOnlyList<DimensionString> strings, ElementId? dimensionTypeId = null)
    {
        var created = new List<CreatedDimension>();
        var failed = new List<FailedString>();
        if (strings.Count == 0)
        {
            return (created, failed);
        }

        DimensionType? type = dimensionTypeId is null ? null : doc.GetElement(dimensionTypeId) as DimensionType;
        double z = view.GenLevel?.Elevation ?? 0;

        using var group = new TransactionGroup(doc, UndoName);
        group.Start();
        foreach (DimensionString planned in strings)
        {
            var (dimension, problem) = TryCreate(doc, view, planned, type, z);
            if (dimension is null)
            {
                foreach (DimensionString fallback in planned.Fallbacks())
                {
                    (dimension, _) = TryCreate(doc, view, fallback, type, z);
                    if (dimension is not null)
                    {
                        break;
                    }
                }
            }

            if (dimension is null)
            {
                failed.Add(new FailedString(planned.Label, problem ?? "Revit rolled it back"));
            }
            else
            {
                created.Add(dimension);
            }
        }

        if (created.Count == 0)
        {
            group.RollBack(); // nothing to undo: leave no empty undo step
        }
        else
        {
            group.Assimilate();
        }

        return (created, failed);
    }

    /// <summary>One string in its own transaction: the created dimension, or Revit's reason for refusing it.</summary>
    private (CreatedDimension? Created, string? Problem) TryCreate(Document doc, ViewPlan view, DimensionString planned, DimensionType? type, double z)
    {
        using var transaction = new Transaction(doc, planned.Label);
        var failures = new RollBackOnError();
        FailureHandlingOptions options = transaction.GetFailureHandlingOptions();
        options.SetFailuresPreprocessor(failures);
        options.SetClearAfterRollback(true);
        transaction.SetFailureHandlingOptions(options);
        transaction.Start();
        try
        {
            var references = new ReferenceArray();
            foreach (RefKey key in planned.Refs)
            {
                var (reference, problem) = _finder.Find(doc, view, key);
                references.Append(reference ?? throw new InvalidOperationException(problem));
            }

            Line line = Line.CreateBound(Xyz(planned.LineStart, z), Xyz(planned.LineEnd, z));
            Dimension dimension = type is null
                ? doc.Create.NewDimension(view, line, references)
                : doc.Create.NewDimension(view, line, references, type);
            ElementId id = dimension.Id;
            return transaction.Commit() == TransactionStatus.Committed && doc.GetElement(id) is Dimension kept
                ? (new CreatedDimension(planned.Label, id.Value, planned.Segments, Measured(kept)), null)
                : (null, failures.Error ?? "Revit rolled it back");
        }
        catch (Exception ex)
        {
            if (transaction.HasStarted() && !transaction.HasEnded())
            {
                transaction.RollBack();
            }

            return (null, ex.Message);
        }
    }

    /// <summary>The dimension's segment values in mm (one value when it has a single segment).</summary>
    public static IReadOnlyList<double> Measured(Dimension dimension) =>
        dimension.NumberOfSegments > 1
            ? dimension.Segments.Cast<DimensionSegment>().Select(s => (s.Value ?? double.NaN) * MmPerFoot).ToList()
            : new[] { (dimension.Value ?? double.NaN) * MmPerFoot };

    private static XYZ Xyz(Pt2 p, double z) => new(p.X / MmPerFoot, p.Y / MmPerFoot, z);

    /// <summary>
    /// Deletes warnings so no dialog stops the run; on an error it keeps Revit's message and rolls the
    /// string's transaction back without a dialog. It never deletes model elements.
    /// </summary>
    private sealed class RollBackOnError : IFailuresPreprocessor
    {
        public string? Error { get; private set; }

        public FailureProcessingResult PreprocessFailures(FailuresAccessor failures)
        {
            foreach (FailureMessageAccessor message in failures.GetFailureMessages())
            {
                if (message.GetSeverity() == FailureSeverity.Warning)
                {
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
