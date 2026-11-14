using Autodesk.Revit.DB;
using ModelHealthChecker.Engine.Models;

namespace ModelHealthChecker.Engine.Services;

/// <summary>A write that failed, and why.</summary>
public sealed record FixFailure(FixWrite Write, string Reason);

/// <summary>What Fix did: the writes applied and those that failed (each rolled back alone).</summary>
public sealed record FixReport(IReadOnlyList<FixWrite> Applied, IReadOnlyList<FixFailure> Failed, string TransactionName);

/// <summary>
/// Applies a FixPlan (F6): one TransactionGroup, assimilated, so the user undoes the whole fix in one step;
/// each write in its own SubTransaction, so a failing write rolls back alone and is listed. Only text
/// parameters are written (the fix values are text). Headless: no UI, so the cloud bundle can use it.
/// </summary>
public sealed class RevitFixer
{
    public FixReport Apply(Document doc, FixPlan plan)
    {
        var applied = new List<FixWrite>();
        var failed = new List<FixFailure>();
        string name = $"Fix {plan.IssueCount} health issue(s)";
        if (plan.Writes.Count == 0)
        {
            return new FixReport(applied, failed, name);
        }

        using var group = new TransactionGroup(doc, name);
        group.Start();
        using (var transaction = new Transaction(doc, name))
        {
            transaction.Start();
            foreach (FixWrite write in plan.Writes)
            {
                using var sub = new SubTransaction(doc);
                sub.Start();
                string? error = TryWrite(doc, write);
                if (error is null)
                {
                    sub.Commit();
                    applied.Add(write);
                }
                else
                {
                    sub.RollBack();
                    failed.Add(new FixFailure(write, error));
                }
            }

            if (transaction.Commit() != TransactionStatus.Committed)
            {
                group.RollBack();
                return new FixReport(Array.Empty<FixWrite>(),
                    plan.Writes.Select(w => new FixFailure(w, "Revit did not commit the fix.")).ToList(), name);
            }
        }

        group.Assimilate();
        return new FixReport(applied, failed, name);
    }

    private static string? TryWrite(Document doc, FixWrite write)
    {
        Element? target = doc.GetElement(new ElementId(write.TargetId));
        if (target is null)
        {
            return "The element no longer exists.";
        }

        Parameter? parameter = Find(target, write.ParameterKey);
        if (parameter is null)
        {
            return $"\"{write.ParameterName}\" not found on the {(write.IsType ? "type" : "element")}.";
        }

        if (parameter.IsReadOnly)
        {
            return $"\"{write.ParameterName}\" is read-only.";
        }

        if (parameter.StorageType != StorageType.String)
        {
            return $"\"{write.ParameterName}\" is a {parameter.StorageType} parameter; fixes write text only.";
        }

        return parameter.Set(write.Value) ? null : $"Revit refused the value \"{write.Value}\".";
    }

    /// <summary>The parameter for a key from ParameterKey: "BIP:&lt;name&gt;", "SP:&lt;guid&gt;" or "NAME:&lt;name&gt;".</summary>
    internal static Parameter? Find(Element element, string key)
    {
        int colon = key.IndexOf(':');
        string kind = colon > 0 ? key[..colon] : "";
        string value = colon > 0 ? key[(colon + 1)..] : key;
        return kind switch
        {
            "BIP" when Enum.TryParse(value, out BuiltInParameter bip) => element.get_Parameter(bip),
            "SP" when Guid.TryParse(value, out Guid guid) => element.get_Parameter(guid),
            "NAME" => element.LookupParameter(value),
            _ => null,
        };
    }
}
