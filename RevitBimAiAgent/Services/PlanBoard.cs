using RevitBimAiAgent.Protocol;

namespace RevitBimAiAgent.Services;

/// <summary>
/// The plans of this Revit session and where each one is. One plan waits at a time: a new one replaces the one
/// waiting (it is never applied). Thread-safe; events arrive on the caller's thread.
/// </summary>
public sealed class PlanBoard
{
    private readonly object _gate = new();
    private readonly Dictionary<string, (ChangePlan Plan, PlanState State)> _plans = [];
    private int _next;

    /// <summary>A plan waits for Apply or Cancel.</summary>
    public event Action<ChangePlan>? Proposed;

    /// <summary>A plan was applied, cancelled, failed or replaced.</summary>
    public event Action<ChangePlan, PlanState>? Closed;

    /// <summary>The plan waiting now, if any.</summary>
    public ChangePlan? Waiting
    {
        get
        {
            lock (_gate)
            {
                return _plans.Values.Where(p => p.State.Status == PlanStatus.Waiting).Select(p => p.Plan).FirstOrDefault();
            }
        }
    }

    public string NextId()
    {
        lock (_gate)
        {
            return "p" + ++_next;
        }
    }

    public void Propose(ChangePlan plan)
    {
        ChangePlan? replaced;
        lock (_gate)
        {
            replaced = _plans.Values.Where(p => p.State.Status == PlanStatus.Waiting).Select(p => p.Plan).FirstOrDefault();
            if (replaced is not null)
            {
                _plans[replaced.Id] = (replaced, new PlanState(replaced.Id, PlanStatus.Replaced, $"Replaced by plan {plan.Id} before it was applied."));
            }

            _plans[plan.Id] = (plan, new PlanState(plan.Id, PlanStatus.Waiting, "Waiting for Apply in Revit's BIM AI Agent pane."));
        }

        if (replaced is not null)
        {
            Closed?.Invoke(replaced, State(replaced.Id));
        }

        Proposed?.Invoke(plan);
    }

    public ChangePlan? Plan(string id)
    {
        lock (_gate)
        {
            return _plans.TryGetValue(id, out var entry) ? entry.Plan : null;
        }
    }

    /// <summary>Where the plan is; an unknown id is an error the model can pass on.</summary>
    public PlanState State(string id)
    {
        lock (_gate)
        {
            return _plans.TryGetValue(id.Trim(), out var entry) ? entry.State
                : throw new InvalidOperationException($"There is no plan \"{id}\" in this Revit session.");
        }
    }

    /// <summary>Ends a waiting plan (applied, cancelled or failed). False when it wasn't waiting any more.</summary>
    public bool Close(PlanState state)
    {
        ChangePlan plan;
        lock (_gate)
        {
            if (!_plans.TryGetValue(state.PlanId, out var entry) || entry.State.Status != PlanStatus.Waiting)
            {
                return false;
            }

            plan = entry.Plan;
            _plans[state.PlanId] = (plan, state);
        }

        Closed?.Invoke(plan, state);
        return true;
    }
}
