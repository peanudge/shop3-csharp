using Shop3.Proving;
using Shop3.State;

namespace Shop3.Hybrid.Heuristics;

/// <summary>The default ordering: every action scores the same, so candidates stay in enumeration order.</summary>
internal sealed class DefinitionOrder : IActionOrdering
{
    public int Score(TheoremProver prover, MixedState stateAfterAction, object goal) => 0;
}
