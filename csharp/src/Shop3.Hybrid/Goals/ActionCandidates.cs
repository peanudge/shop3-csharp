using Shop3.Hybrid.Heuristics;
using Shop3.Model;
using Shop3.Planning;
using Shop3.Proving;
using Shop3.State;
using Shop3.Syntax;
using Shop3.Unification;

namespace Shop3.Hybrid.Goals;

/// <summary>
/// A ground action applicable in the current state, e.g. <c>(!turn-on lamp1)</c>, with the key of the state it
/// leads to, its ordering score and its enumeration position.
/// </summary>
internal sealed record ActionCandidate(object Action, string NextStateKey, int Score, int Order);

/// <summary>The action candidates of a goal task (design spec, "goal task 처리" 3).</summary>
internal static class ActionCandidates
{
    /// <summary>
    /// Every ground applicable instance of the allowed operators (<paramref name="allowed"/> null: all operators
    /// whose names do not start with <c>!!</c>), in operator definition order and then the prover's satisfier order.
    /// Each is applied to <paramref name="state"/> on trial and retracted; the state is unchanged on return.
    /// Instances whose head stays non-ground, and instances whose application fails, are left out. An action is listed
    /// once, for its first satisfier: a precondition variable absent from the head (e.g. <c>?t</c> in
    /// <c>(tool ?t)</c>) gives the same action per satisfier, and the planner's application re-solves the
    /// precondition and uses the first one. <paramref name="checkLimits"/> is called per satisfier.
    /// </summary>
    public static List<ActionCandidate> Enumerate(TheoremProver prover, Domain domain, MixedState state,
        IReadOnlySet<Symbol>? allowed, IActionOrdering ordering, object goal, Action checkLimits)
    {
        var result = new List<ActionCandidate>();
        foreach (var (name, op) in InDefinitionOrder(domain))
        {
            checkLimits();
            if (name.Name.StartsWith("!!", StringComparison.Ordinal)) continue;
            if (allowed is not null && !allowed.Contains(name)) continue;

            // Head and precondition renamed together, so the precondition's bindings apply to the head.
            var std = (Cons)Unifier.Standardize(Lisp.List(op.Head, op.Precondition));
            object head = std.Car, pre = ((Cons)std.Cdr).Car;
            IReadOnlyList<Bindings> satisfiers = Lisp.IsNil(pre)
                ? [Bindings.Empty]
                : prover.FindSatisfiers(pre, state, Bindings.Empty, justOne: false);
            var seen = new List<object>();
            foreach (var b in satisfiers)
            {
                checkLimits();
                var action = Unifier.Substitute(head, b);
                if (!Unifier.IsGround(action)) continue;
                if (seen.Exists(s => Lisp.Equal(s, action))) continue;
                seen.Add(action);
                // No protections on trial: a protection violation fails when the planner applies the action.
                var tag = state.Tag();
                try
                {
                    if (OperatorApplication.Apply(prover, state, action, op, null, ProtectionList.Empty) is null) continue;
                    var key = StateKey.Of(state);
                    result.Add(new ActionCandidate(action, key, ordering.Score(prover, state, key, goal), result.Count));
                }
                finally
                {
                    state.RetractTo(tag);
                }
            }
        }
        return result;
    }

    /// <summary>
    /// The domain's operators in definition order. The parser adds a domain's items last to first (the Lisp pushes
    /// them), and <see cref="Domain.Operators"/> is a dictionary that is only added to, so it enumerates in insertion
    /// order: reversed, that is the definition order.
    /// </summary>
    static IEnumerable<KeyValuePair<Symbol, OperatorDef>> InDefinitionOrder(Domain domain) => domain.Operators.Reverse();
}
