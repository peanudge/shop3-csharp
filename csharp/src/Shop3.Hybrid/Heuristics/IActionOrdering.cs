using Shop3.Proving;
using Shop3.State;

namespace Shop3.Hybrid.Heuristics;

/// <summary>
/// Orders a goal task's action candidates (design spec, "휴리스틱"): a lower score is tried first; equal scores keep
/// the enumeration order (operator definition order, then the prover's satisfier order). Same input, same order.
/// </summary>
internal interface IActionOrdering
{
    /// <summary>
    /// The score of an action, given the state right after applying it (with its <see cref="Goals.StateKey"/>) and the
    /// goal <c>g</c> it pursues.
    /// </summary>
    int Score(TheoremProver prover, MixedState stateAfterAction, string stateKey, object goal);
}
