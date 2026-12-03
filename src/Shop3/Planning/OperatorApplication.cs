using Shop3.Evaluation;
using Shop3.Model;
using Shop3.Proving;
using Shop3.State;
using Shop3.Syntax;
using Shop3.Unification;

namespace Shop3.Planning;

/// <summary>
/// The outcome of a successful APPLY-OPERATOR: the planned action, the state tag to retract to, the new protections,
/// its cost and unifier.
/// </summary>
internal sealed record AppliedOperator(object Action, int Tag, ProtectionList Protections, object Cost, Substitution? Unifier);

/// <summary>
/// Port of APPLY-OPERATOR and its effect helpers (shop3/planning-engine/task-reductions.lisp:68-254), including
/// <c>(:protection a)</c> effects (protections.lisp:62-112).
/// </summary>
internal static class OperatorApplication
{
    static readonly Symbol Forall = Symbol.Intern("FORALL"), Fail = Symbol.Intern("FAIL"), Protection = Symbol.Keyword("PROTECTION"),
        ExplanationKw = Symbol.Keyword("EXPLANATION");

    /// <summary>
    /// APPLY-OPERATOR (:68). Returns null for FAIL. On success the state has been changed (deletions, then additions)
    /// and <see cref="AppliedOperator.Tag"/> undoes exactly those changes. Returns null, with the state unchanged, also
    /// when the changes violate one of <paramref name="protections"/>. With <paramref name="explanation"/> the action is
    /// annotated as the Lisp does under <c>:explanation t</c> (:139).
    /// </summary>
    public static AppliedOperator? Apply(TheoremProver prover, MixedState state, object taskBody, OperatorDef op,
        Substitution? inUnifier, ProtectionList protections, bool explanation = false)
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
        if (explanation) headSubbed = Explain(prover, state, op, headSubbed, Substitution.Apply(preconditions, unifier));

        // :155-158 (eval (apply-substitution cost-fun unifier)); a non-number cost counts as 1.
        var costValue = prover.Evaluator.Eval(Substitution.Apply(costFun, unifier));
        var cost = Numbers.IsNumber(costValue) ? costValue : 1L;

        var tempdel = ProcessEffectList(prover, state, delsSubbed); // :160 process-delete-list
        var tempadd = ProcessEffectList(prover, state, addsSubbed); // :163 process-add-list

        var tag = state.Tag(); // :165, before any change

        // :170 DELETE-PROTECTIONS: a (:protection a) deletion lowers a's count, any other one leaves the state.
        var protections1 = protections;
        foreach (var d in tempdel)
        {
            if (IsProtection(d)) protections1 = protections1.Delete(Second(d));
            else state.Delete(d);
        }
        foreach (var a in tempadd) // :172
        {
            if (IsProtection(a)) continue;
            if (!Unifier.IsGround(a))
                throw new ShopEvaluationException($"Attempting to add non-ground literal {SExprPrinter.Prin1(a)} to state.");
            state.Add(a);
        }

        // :184 PROTECTION-OK, after the deletions and additions: a violated protection undoes them and fails.
        foreach (var p in protections1.Entries)
        {
            if (prover.FindSatisfiers(p.Atom, state, Bindings.Empty, justOne: true).Count == 0)
            {
                state.RetractTo(tag);
                return null;
            }
        }
        protections = protections1;

        // :190 the protections this operator adds must hold in the new state.
        foreach (var a in tempadd)
        {
            if (!IsProtection(a)) continue;
            if (prover.FindSatisfiers(Lisp.List(Second(a)), state, Bindings.Empty, justOne: true).Count == 0)
                throw new ShopPlanningException($"Adding a protection {SExprPrinter.Print(a)} that is violated in state.");
            protections = protections.Add(Second(a));
        }
        return new AppliedOperator(headSubbed, tag, protections, cost, unifier);
    }

    /// <summary>
    /// :139 <c>`(,(first head-subbed) ,@(mapcar #'list (rest (second operator)) (rest head-subbed)) :explanation
    /// ,(explain-satisfier (apply-substitution preconditions unifier) state))</c>: each argument paired with the
    /// variable of the operator head as written, then the explanation of the precondition, in the state before the
    /// operator's effects.
    /// </summary>
    static object Explain(TheoremProver prover, MixedState state, OperatorDef op, object headSubbed, object preconditions)
    {
        var items = new List<object> { headSubbed is Cons hc ? hc.Car : Symbol.Nil };
        object vars = op.Head is Cons oc ? oc.Cdr : Symbol.Nil, args = headSubbed is Cons hc2 ? hc2.Cdr : Symbol.Nil;
        for (; vars is Cons v && args is Cons a; vars = v.Cdr, args = a.Cdr) items.Add(Lisp.List(v.Car, a.Car));
        items.Add(ExplanationKw);
        items.Add(prover.ExplainSatisfier(preconditions, state));
        return Lisp.List([.. items]);
    }

    static bool IsProtection(object effect) => effect is Cons { Car: var h } && ReferenceEquals(h, Protection);

    static object Second(object x) => x is Cons { Cdr: Cons c } ? c.Car : Symbol.Nil;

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
            // (eql (car d) 'forall) on an entry that is not a list: SBCL signals a TYPE-ERROR.
            if (e is not Cons && !Lisp.IsNil(e))
                throw new ShopPlanningException($"The value {SExprPrinter.Print(e)} is not of type LIST (in effect list {SExprPrinter.Print(effects)})");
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
