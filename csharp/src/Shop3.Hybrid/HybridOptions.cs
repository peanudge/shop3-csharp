namespace Shop3.Hybrid;

/// <summary>How the goal reducer orders the operators that may achieve a goal.</summary>
public enum ActionOrdering
{
    /// <summary>The order the operators are defined in the domain.</summary>
    DefinitionOrder,
    /// <summary>Operators whose effects satisfy more of the goal come first.</summary>
    GoalCount,
    /// <summary>
    /// Operators after which the delete-relaxed plan to the goal is shorter come first (h_FF, ADR-019); actions after
    /// which the relaxation does not reach the goal come last.
    /// </summary>
    RelaxedPlan,
}

/// <summary>
/// Options of <see cref="HybridShop3Library.FindPlans"/>, how goal tasks <c>(:goal g)</c> are pursued. There is no on/off
/// switch: <see cref="HybridShop3Library"/> always plans goal tasks, and <c>Shop3Library</c> never does (ADR-018).
/// </summary>
public sealed record HybridOptions
{
    /// <summary>The order in which a goal task's action candidates are tried.</summary>
    public ActionOrdering ActionOrdering { get; init; } = ActionOrdering.DefinitionOrder;

    /// <summary>
    /// The most refinements (goal-method and action candidates applied) on one search path of one goal task's pursuit,
    /// the goal task and the goal tasks posted again for it together. Reached: no more candidates on that path.
    /// </summary>
    public int MaxStepsPerGoal { get; init; } = 20;

    /// <summary>
    /// Names of the operators the reducer may use as actions; null means all operators except those whose names start
    /// with <c>!!</c>. A name the domain has no operator for, or one starting with <c>!!</c>, makes <c>FindPlans</c>
    /// throw <see cref="ArgumentException"/> at the first goal task.
    /// </summary>
    public IReadOnlyList<string>? Operators { get; init; }

    /// <summary>
    /// When true, a goal task that the delete relaxation proves unreachable from the current state yields no
    /// candidates (ADR-019). It cuts only subtrees that cannot reach the goal, so the plans found are the same; only the
    /// time to find them, or to prove there are none, changes. Set false for domains whose functions have side effects.
    /// </summary>
    public bool PruneUnreachableGoals { get; init; } = true;
}
