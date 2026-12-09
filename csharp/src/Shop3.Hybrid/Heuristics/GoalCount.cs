using Shop3.Proving;
using Shop3.State;
using Shop3.Syntax;
using Shop3.Unification;

namespace Shop3.Hybrid.Heuristics;

/// <summary>
/// Scores an action by how much of the goal is still unmet after it: the number of top-level <c>and</c> conjuncts of
/// <c>g</c> not satisfied in the state after the action, or 1 or 0 for a goal that is not an <c>and</c>. Fewer unmet
/// conjuncts come first. A conjunct with unbound variables counts as met when some binding satisfies it.
/// </summary>
internal sealed class GoalCount : IActionOrdering
{
    static readonly Symbol And = Symbol.Intern("AND");

    public int Score(TheoremProver prover, MixedState stateAfterAction, string stateKey, object goal)
    {
        if (goal is Cons { Car: Symbol { IsKeyword: false, Name: "AND" } head, Cdr: var conjuncts } && ReferenceEquals(head, And))
        {
            int unmet = 0;
            foreach (var conjunct in Lisp.Iterate(conjuncts))
                if (!Holds(prover, stateAfterAction, conjunct)) unmet++;
            return unmet;
        }
        return Holds(prover, stateAfterAction, goal) ? 0 : 1;
    }

    static bool Holds(TheoremProver prover, MixedState state, object formula) =>
        prover.FindSatisfiers(formula, state, Bindings.Empty, justOne: true).Count > 0;
}
