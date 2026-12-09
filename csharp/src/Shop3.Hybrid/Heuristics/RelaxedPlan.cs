using Shop3.Proving;
using Shop3.State;

namespace Shop3.Hybrid.Heuristics;

/// <summary>
/// h_FF ordering (design spec 2026-12-09, "RelaxedPlan"): the score of an action is the length of the relaxed plan
/// from the state after it to the goal. Actions after which the relaxation never reaches the goal (unreachable or
/// unknown) come last.
/// </summary>
internal sealed class RelaxedPlan(RelaxedEstimates estimates) : IActionOrdering
{
    public int Score(TheoremProver prover, MixedState stateAfterAction, string stateKey, object goal) =>
        estimates.Get(prover, stateAfterAction, stateKey, goal).PlanLength ?? int.MaxValue;
}
