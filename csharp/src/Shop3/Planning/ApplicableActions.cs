using Shop3.Model;
using Shop3.Proving;
using Shop3.State;
using Shop3.Syntax;
using Shop3.Unification;

namespace Shop3.Planning;

/// <summary>One ground action applicable in a state: the operator's head with its variables bound, and the operator.</summary>
internal sealed record ApplicableAction(object Head, OperatorDef Operator);

/// <summary>
/// Which ground actions can be applied in a state (ADR-039)? For every operator of the domain, the satisfiers of its
/// precondition in the state, each binding the operator's head. Internal operators (<c>!!</c>, such as SHOP3's own
/// <c>!!INOP</c> that every domain defines) are bookkeeping, not actions, and are left out. The operators are
/// standardized once, when this is made; <see cref="In"/> only proves. The answer is what
/// <see cref="OperatorApplication.Apply"/> would accept as a task in that state: a head whose precondition holds.
/// <para>
/// Order: operators in the order the domain defines them; within an operator, the order the prover gives satisfiers in.
/// That order depends on the order the state's atoms were added (the state keeps each predicate's atoms in that order,
/// as the Lisp original does), so two states with the same atoms added in another order can list the same actions in
/// another order. The answer is not sorted. A caller that needs a fixed order sorts it.
/// </para>
/// <para>
/// A head appears once, at its first satisfier: satisfiers that differ only in precondition variables the head does not
/// mention give the same action. A satisfier that leaves the head non-ground (a head variable the precondition does not
/// bind) is skipped: such an action cannot be listed as a ground action.
/// </para>
/// </summary>
internal sealed class ApplicableActions
{
    sealed record Prepared(OperatorDef Operator, object Head, object Precondition);

    readonly List<Prepared> operators = [];

    /// <summary>Standardizes every operator of <paramref name="domain"/> once (one renaming per operator).</summary>
    public ApplicableActions(Domain domain)
    {
        // Domain.Operators enumerates last-defined first; reversed, it is definition order (as Grounder.Compile).
        foreach (var (name, op) in domain.Operators.Reverse())
        {
            if (name.Name.StartsWith("!!", StringComparison.Ordinal)) continue;
            var std = Lisp.Iterate(Unifier.Standardize(Lisp.List(op.Head, op.Precondition))).ToList();
            operators.Add(new Prepared(op, std[0], std[1]));
        }
    }

    /// <summary>
    /// The ground actions applicable in <paramref name="state"/>, in the order described on the class. Leaves
    /// <paramref name="state"/> unchanged.
    /// </summary>
    public IReadOnlyList<ApplicableAction> In(TheoremProver prover, MixedState state)
    {
        var result = new List<ApplicableAction>();
        var seen = new HashSet<object>(LispEqualComparer.Instance);
        foreach (var p in operators)
        {
            var satisfiers = Lisp.IsNil(p.Precondition)
                ? [Bindings.Empty]
                : prover.FindSatisfiers(p.Precondition, state, Bindings.Empty, justOne: false);
            foreach (var b in satisfiers)
            {
                var head = Unifier.Substitute(p.Head, b);
                if (Unifier.IsGround(head) && seen.Add(head)) result.Add(new ApplicableAction(head, p.Operator));
            }
        }
        return result;
    }
}
