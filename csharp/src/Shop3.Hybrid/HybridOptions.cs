namespace Shop3.Hybrid;

/// <summary>How the goal reducer orders the operators that may achieve a goal.</summary>
public enum ActionOrdering
{
    /// <summary>The order the operators are defined in the domain.</summary>
    DefinitionOrder,
    /// <summary>Operators whose effects satisfy more of the goal come first.</summary>
    GoalCount,
}

/// <summary>
/// Options of <see cref="HybridShop3Library.FindPlans"/>, how goal tasks <c>(:goal g)</c> are pursued. There is no on/off
/// switch: <see cref="HybridShop3Library"/> always plans goal tasks, and <c>Shop3Library</c> never does (ADR-018).
/// </summary>
public sealed record HybridOptions
{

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
}
