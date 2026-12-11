namespace Shop3.Hybrid;

/// <summary>
/// Options of <see cref="HybridShop3Library.FindPlans"/>, how goal tasks <c>(:goal g)</c> are pursued. There is no on/off
/// switch: <see cref="HybridShop3Library"/> always plans goal tasks, and <c>Shop3Library</c> never does (ADR-018).
/// <para>
/// A goal task is planned by its goal methods first, then by classical search over the domain's declared actions
/// (<c>:action</c>, builder <c>.Action</c>): greedy best-first search on h_FF over the actions' lifted successors finds
/// plans to the goal; each plan is one candidate, the next plan comes when the planner backtracks into the goal task. Plain
/// operators are never used, and a domain without actions gets no plan from the solver. A goal or action the solver
/// cannot handle, or a search beyond its limits, makes <c>FindPlans</c> throw
/// <see cref="Planning.ShopPlanningException"/> naming the goal. The solver ignores <c>OptimizeCost</c>: it counts
/// actions, not cost, and gives one plan per goal state it reaches.
/// </para>
/// </summary>
public sealed record HybridOptions
{
    /// <summary>
    /// The most refinements (goal-method candidates applied, and actions of solver plans) on one search path of one
    /// goal task's pursuit, the goal task and the goal tasks posted again for it together. Reached: no more candidates
    /// on that path. The default is 100, which covers the 3-second operating envelope (ADR-028); the cap is not a search-time
    /// limit, use <c>PlanOptions.TimeLimit</c> for that.
    /// </summary>
    public int MaxStepsPerGoal { get; init; } = 100;
}
