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

/// <summary>How the goal reducer searches for actions that achieve a goal task <c>(:goal g)</c> (ADR-022).</summary>
public enum GoalSearch
{
    /// <summary>
    /// A classical solver: the domain's declared actions (<c>:action</c>, builder <c>.Action</c>) are grounded, and
    /// greedy best-first search on h_FF finds plans to the goal; each plan is one candidate, the next plan comes when
    /// the planner backtracks into the goal task. Goal methods are still tried first. Plain operators are never used,
    /// and a domain without actions gets no plan from the solver. A goal or action the solver cannot handle, or a
    /// grounding beyond its limits, makes <c>FindPlans</c> throw <see cref="Planning.ShopPlanningException"/> naming
    /// the goal; nothing falls back. Ignores <see cref="Operators"/>, <see cref="ActionOrdering"/> and
    /// <see cref="PruneUnreachableGoals"/>. Ignores <c>OptimizeCost</c>: the solver counts actions, not cost, and gives
    /// one plan per goal state it reaches.
    /// </summary>
    Classical,
    /// <summary>
    /// Depth-first over the applicable actions, in <see cref="HybridOptions.ActionOrdering"/>'s order, with the goal
    /// posted again after each one. Needs no grounding, so it has no fallback. Does not ignore <c>OptimizeCost</c>:
    /// backtracking reaches every plan within <see cref="HybridOptions.MaxStepsPerGoal"/>, so the planner's cost
    /// search sees the cheaper ones. Use it when a goal task needs the cheapest plan.
    /// </summary>
    DepthFirst,
}

/// <summary>
/// Options of <see cref="HybridShop3Library.FindPlans"/>, how goal tasks <c>(:goal g)</c> are pursued. There is no on/off
/// switch: <see cref="HybridShop3Library"/> always plans goal tasks, and <c>Shop3Library</c> never does (ADR-018).
/// </summary>
public sealed record HybridOptions
{
    /// <summary>How a goal task's actions are searched for (ADR-022).</summary>
    public GoalSearch GoalSearch { get; init; } = GoalSearch.Classical;

    /// <summary>The order in which a goal task's action candidates are tried (<see cref="GoalSearch.DepthFirst"/>).</summary>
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
    /// When true, a goal task on the depth-first path that the delete relaxation proves unreachable from the current
    /// state yields no candidates (ADR-019). The classical solver does the same with h = infinity. It cuts only
    /// subtrees that cannot reach the goal, so the plans found are the same; only the time to find them, or to prove
    /// there are none, changes. Set false for domains whose functions have side effects.
    /// </summary>
    public bool PruneUnreachableGoals { get; init; } = true;
}
