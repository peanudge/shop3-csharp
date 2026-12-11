namespace Shop3.Hybrid.Classical;

/// <summary>
/// Why the classical solver cannot handle a goal task: an action it cannot compile, a goal it cannot ground, or a
/// grounding beyond <see cref="ClassicalLimits"/> (spec 2026-12-11 §4.4). <see cref="ClassicalGoalSearch"/> turns it
/// into a <see cref="Planning.ShopPlanningException"/> that names the goal.
/// </summary>
internal sealed class ClassicalSolverException(string reason) : Shop3Exception(reason);
