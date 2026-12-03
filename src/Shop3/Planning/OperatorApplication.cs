using Shop3.Evaluation;
using Shop3.Model;
using Shop3.Proving;
using Shop3.State;
using Shop3.Syntax;
using Shop3.Unification;

namespace Shop3.Planning;

/// <summary>The outcome of a successful APPLY-OPERATOR: the planned action, the state tag to retract to, its cost and unifier.</summary>
internal sealed record AppliedOperator(object Action, int Tag, object Cost, Substitution? Unifier);

/// <summary>
/// Port of APPLY-OPERATOR and its effect helpers (shop3/planning-engine/task-reductions.lisp:68-254). Protections
/// (<c>(:protection ...)</c> effects) are Task 16 and rejected with <see cref="NotSupportedException"/>.
/// </summary>
internal static class OperatorApplication
{
    static readonly Symbol Forall = Symbol.Intern("FORALL"), Fail = Symbol.Intern("FAIL"), Protection = Symbol.Keyword("PROTECTION");

    /// <summary>
    /// APPLY-OPERATOR (:68). Returns null for FAIL. On success the state has been changed (deletions, then additions)
    /// and <see cref="AppliedOperator.Tag"/> undoes exactly those changes.
    /// </summary>
    public static AppliedOperator? Apply(TheoremProver prover, MixedState state, object taskBody, OperatorDef op, Substitution? inUnifier)
    {
        // :79 (standardize operator): one renaming for every part of the operator.
        var std = Lisp.Iterate(Unifier.Standardize(Lisp.List(op.Head, op.Precondition, op.Delete, op.Add, op.Cost))).ToList();
        object head = std[0], preconditions = std[1], deletions = std[2], additions = std[3], costFun = std[4];

        // :87 arity check; the Lisp CERROR is fatal in a non-interactive run.
        if (Lisp.IsList(head) && Lisp.IsList(taskBody) && Lisp.Length(taskBody) != Lisp.Length(head))
            throw new ShopPlanningException(
                $"task arity mismatch: task {SExprPrinter.Prin1(taskBody)} does not match operator head {SExprPrinter.Prin1(op.Head)}");

        // :101 (unify head (apply-substitution task-body in-unifier))
        var unified = Unifier.Unify(head, Substitution.Apply(taskBody, inUnifier), Bindings.Empty);
        if (unified is null) return null;
        // :112 (compose-substitutions operator-unifier in-unifier)
        var operatorUnifier = Substitution.Compose(Substitution.From(unified), inUnifier);

        // :115 preconditions: one satisfier only (:just-one t), no backtracking over bindings.
        Substitution? firstAnswer = null;
        if (!Lisp.IsNil(preconditions))
        {
            var pre = Substitution.Apply(preconditions, operatorUnifier);
            var pu = prover.FindSatisfiers(pre, state, Bindings.Empty, justOne: true);
            if (pu.Count == 0) return null;
            firstAnswer = Substitution.From(pu[0]);
        }
        // :128 (compose-substitutions operator-unifier (car pu))
        var unifier = Substitution.Compose(operatorUnifier, firstAnswer);
        var delsSubbed = Substitution.Apply(deletions, unifier);
        var addsSubbed = Substitution.Apply(additions, unifier);
        var headSubbed = Substitution.Apply(head, unifier);

        // :155-158 (eval (apply-substitution cost-fun unifier)); a non-number cost counts as 1.
        var costValue = prover.Evaluator.Eval(Substitution.Apply(costFun, unifier));
        var cost = Numbers.IsNumber(costValue) ? costValue : 1L;

        var tempdel = ProcessEffectList(prover, state, delsSubbed); // :160 process-delete-list
        var tempadd = ProcessEffectList(prover, state, addsSubbed); // :163 process-add-list
        if (tempdel.Concat(tempadd).Any(IsProtection))
            throw new NotSupportedException("(:protection ...) effects are not supported yet (planned: Task 16)");

        var tag = state.Tag(); // :165, before any change
        foreach (var d in tempdel) state.Delete(d); // :170 delete-protections → delete-atom-from-state
        foreach (var a in tempadd)                  // :172
        {
            if (!Unifier.IsGround(a))
                throw new ShopEvaluationException($"Attempting to add non-ground literal {SExprPrinter.Prin1(a)} to state.");
            state.Add(a);
        }
        // :184 protection-ok holds trivially without protections; :190 adds none.
        return new AppliedOperator(headSubbed, tag, cost, unifier);
    }

    static bool IsProtection(object effect) => effect is Cons { Car: var h } && ReferenceEquals(h, Protection);

    /// <summary>
    /// PROCESS-DELETE-LIST (:214) / PROCESS-ADD-LIST (:230) — the two are identical: FAIL entries are skipped,
    /// FORALL effects expand over all satisfiers of their condition, and every atom is added with
    /// <c>(shop-union (list atom) acc :test #'equal)</c> (:226/:227, :242/:243), which puts it in front and drops an
    /// EQUAL atom already collected — so the result is in reverse order.
    /// </summary>
    static List<object> ProcessEffectList(TheoremProver prover, MixedState state, object effects)
    {
        var acc = new List<object>();
        foreach (var e in Lisp.Iterate(effects))
        {
            if (ReferenceEquals(e, Fail)) continue;
            if (e is Cons { Car: var h } && ReferenceEquals(h, Forall))
            {
                var parts = Lisp.Iterate(e).ToList();
                object bounds = parts.Count > 2 ? parts[2] : Symbol.Nil, body = parts.Count > 3 ? parts[3] : Symbol.Nil;
                foreach (var m2 in prover.FindSatisfiers(bounds, state, Bindings.Empty, justOne: false))
                    foreach (var e1 in Lisp.Iterate(Unifier.Substitute(body, m2)))
                        acc = ShopUnion.Union([e1], acc, Lisp.Equal);
            }
            else acc = ShopUnion.Union([e], acc, Lisp.Equal);
        }
        return acc;
    }
}
