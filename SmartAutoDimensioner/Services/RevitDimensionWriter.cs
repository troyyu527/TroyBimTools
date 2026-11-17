using Autodesk.Revit.DB;
using SmartAutoDimensioner.Models;

namespace SmartAutoDimensioner.Services;

/// <summary>
/// Creates the planned strings in a plan view (F7): one TransactionGroup, assimilated, so the user undoes the
/// whole run in one step; inside it each string has its own Transaction, so Revit checks each one on commit
/// and a string it refuses (an exception, or an error such as "references have become invalid") rolls back
/// alone. A refused string with wall centerlines is retried without the walls Revit refuses (each reported
/// with Revit's message), then without any wall; otherwise it is reported with Revit's message. Each kept
/// dimension's segments are read back after its commit (N2).
/// </summary>
public sealed class RevitDimensionWriter
{
    public const string UndoName = "Smart Auto-Dimension";
    private const double MmPerFoot = 304.8;

    private readonly ReferenceFinder _finder;

    public RevitDimensionWriter(ReferenceFinder finder) => _finder = finder;

    /// <summary>
    /// Creates the strings in the view and tags each one (F8); dimensionTypeId null uses the project's default
    /// linear type. With replace, the tool's earlier dimensions in this view are deleted first, in the same
    /// undo step (a rerun replaces them; the user's own dimensions carry no tag and are never touched).
    /// </summary>
    public (IReadOnlyList<CreatedDimension> Created, IReadOnlyList<FailedString> Failed, int Replaced) Write(Document doc, ViewPlan view,
        IReadOnlyList<DimensionString> strings, ElementId? dimensionTypeId = null, bool replace = true, Action<Document>? alsoSave = null)
    {
        var created = new List<CreatedDimension>();
        var failed = new List<FailedString>();
        IReadOnlyList<ElementId> earlier = replace ? ToolMarkStore.FindTagged(doc, view) : Array.Empty<ElementId>();
        if (strings.Count == 0 && earlier.Count == 0)
        {
            return (created, failed, 0);
        }

        DimensionType? type = dimensionTypeId is null ? null : doc.GetElement(dimensionTypeId) as DimensionType;
        double z = view.GenLevel?.Elevation ?? 0;

        using var group = new TransactionGroup(doc, UndoName);
        group.Start();
        int replaced = earlier.Count == 0 ? 0 : Delete(doc, earlier, "Remove earlier Smart Auto-Dimensions");
        foreach (DimensionString planned in strings)
        {
            var (dimension, problem) = TryCreate(doc, view, planned, type, z);
            if (dimension is null && planned.Refs.Any(r => r.Kind == RefKind.WallCenter))
            {
                // Find the wall centerlines Revit refuses and keep the string with the other walls
                IReadOnlyDictionary<RefKey, string> refused = RefusedWalls(doc, view, planned, type, z);
                failed.AddRange(refused.Select(r => new FailedString($"Wall {r.Key.ElementId} centerline (left out of: {planned.Label})", r.Value)));
                if (refused.Count > 0 && planned.Without(refused.ContainsKey, $", without {refused.Count} refused wall{(refused.Count == 1 ? "" : "s")}") is { } kept)
                {
                    (dimension, _) = TryCreate(doc, view, kept, type, z);
                }
            }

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

        if (created.Count == 0 && replaced == 0)
        {
            group.RollBack(); // nothing to undo: leave no empty undo step
        }
        else
        {
            if (alsoSave is not null)
            {
                // e.g. the pane's settings: in the same undo step, so one Undo takes back the run and its settings
                using var save = new Transaction(doc, "Save Smart Auto-Dimension settings");
                save.Start();
                alsoSave(doc);
                save.Commit();
            }

            group.Assimilate();
        }

        return (created, failed, replaced);
    }

    /// <summary>"Remove tool dimensions" (F8): deletes the tool's tagged dimensions in the view, as one undo step.</summary>
    public int RemoveToolDimensions(Document doc, View view)
    {
        IReadOnlyList<ElementId> tagged = ToolMarkStore.FindTagged(doc, view);
        return tagged.Count == 0 ? 0 : Delete(doc, tagged, "Remove Smart Auto-Dimensions");
    }

    /// <summary>
    /// Live offset: moves the tool's dimensions in the view sideways onto the planned strings' lines (as the
    /// planner places them at the new offset), as one undo step; returns how many moved.
    /// </summary>
    public int MoveToolDimensions(Document doc, View view, IReadOnlyList<DimensionString> planned)
    {
        var placed = new List<PlacedDimension>();
        foreach (ElementId id in ToolMarkStore.FindTagged(doc, view))
        {
            if (doc.GetElement(id) is Dimension { Curve: Line line } dimension)
            {
                var elements = dimension.References.Cast<Reference>().Select(r => r.ElementId.Value).ToList();
                placed.Add(new PlacedDimension(id.Value, elements, new Pt2(line.Origin.X * MmPerFoot, line.Origin.Y * MmPerFoot),
                    new Pt2(line.Direction.X, line.Direction.Y)));
            }
        }

        IReadOnlyList<(long Id, Pt2 Move)> moves = LiveMove.Moves(placed, planned);
        if (moves.Count == 0)
        {
            return 0;
        }

        using var transaction = new Transaction(doc, "Move Smart Auto-Dimensions");
        var failures = new RollBackOnError();
        FailureHandlingOptions options = transaction.GetFailureHandlingOptions();
        options.SetFailuresPreprocessor(failures);
        options.SetClearAfterRollback(true);
        transaction.SetFailureHandlingOptions(options);
        transaction.Start();
        foreach (var (id, move) in moves)
        {
            ElementTransformUtils.MoveElement(doc, new ElementId(id), new XYZ(move.X / MmPerFoot, move.Y / MmPerFoot, 0));
        }

        return transaction.Commit() == TransactionStatus.Committed
            ? moves.Count
            : throw new InvalidOperationException(failures.Error ?? "Revit refused the move");
    }

    private static int Delete(Document doc, IReadOnlyList<ElementId> ids, string name)
    {
        using var transaction = new Transaction(doc, name);
        transaction.Start();
        int deleted = doc.Delete(ids.ToList()).Count(id => ids.Contains(id));
        transaction.Commit();
        return deleted;
    }

    /// <summary>
    /// The wall centerline references of a refused string that Revit refuses, with its reason: the walls are
    /// tried with the string's other references, halving the set that fails until single walls remain. The
    /// trials run in a transaction group that is rolled back, so they leave nothing behind.
    /// </summary>
    private IReadOnlyDictionary<RefKey, string> RefusedWalls(Document doc, ViewPlan view, DimensionString planned, DimensionType? type, double z)
    {
        var refused = new Dictionary<RefKey, string>();
        var anchors = planned.Refs.Where(r => r.Kind != RefKind.WallCenter).ToList();
        if (anchors.Count == 0)
        {
            return refused;
        }

        var walls = planned.Refs.Where(r => r.Kind == RefKind.WallCenter).ToList();
        using var trials = new TransactionGroup(doc, "Find refused wall centerlines");
        trials.Start();
        void Search(List<RefKey> set)
        {
            var refs = planned.Refs.Where(r => anchors.Contains(r) || set.Contains(r)).ToList();
            string? problem = Trial(doc, view, planned with { Refs = refs }, type, z);
            if (problem is null)
            {
                return;
            }

            if (set.Count == 1)
            {
                refused[set[0]] = problem;
                return;
            }

            Search(set.Take(set.Count / 2).ToList());
            Search(set.Skip(set.Count / 2).ToList());
        }

        Search(walls);
        trials.RollBack();
        return refused;
    }

    /// <summary>A trial dimension through the references, committed so Revit checks it (the caller rolls it back); null when Revit takes it.</summary>
    private string? Trial(Document doc, ViewPlan view, DimensionString planned, DimensionType? type, double z)
    {
        using var transaction = new Transaction(doc, "Trial");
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
            _ = type is null ? doc.Create.NewDimension(view, line, references) : doc.Create.NewDimension(view, line, references, type);
            return transaction.Commit() == TransactionStatus.Committed ? null : failures.Error ?? "Revit rolled it back";
        }
        catch (Exception ex)
        {
            if (transaction.HasStarted() && !transaction.HasEnded())
            {
                transaction.RollBack();
            }

            return ex.Message;
        }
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
            ToolMarkStore.Tag(dimension);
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
