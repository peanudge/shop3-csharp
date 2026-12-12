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
/// Why <see cref="OperatorApplication.TryApply"/> could not apply an operator (ADR-040). One of
/// <see cref="HeadMismatch"/>, <see cref="PreconditionFailed"/> and <see cref="ProtectionViolated"/>.
/// </summary>
internal abstract record ApplyFailure
{
    ApplyFailure() { }

    /// <summary>The task does not unify with the operator's head: the head as the domain writes it, and the task.</summary>
    public sealed record HeadMismatch(object Head, object Task) : ApplyFailure;

    /// <summary>
    /// The precondition has no satisfier in the state. <see cref="Literal"/> is the first of its conjuncts, in the
    /// order the prover proves them (as written), whose conjunction with the ones before it has no satisfier; it is
    /// written with the head's bindings applied. <see cref="Precondition"/> is the whole precondition, with the same
    /// bindings.
    /// </summary>
    public sealed record PreconditionFailed(object Literal, object Precondition) : ApplyFailure;

    /// <summary>The effects made <see cref="Protection"/>, a protected atom, false. The state is unchanged.</summary>
    public sealed record ProtectionViolated(object Protection) : ApplyFailure;
}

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
        Substitution? inUnifier, ProtectionList protections, bool explanation = false) =>
        Apply(prover, state, taskBody, op, inUnifier, protections, explanation, diagnose: false, out _);

    /// <summary>
    /// <see cref="Apply(TheoremProver, MixedState, object, OperatorDef, Substitution?, ProtectionList, bool)"/>, also
    /// telling why it failed (ADR-040): <paramref name="failure"/> is null on success and names the cause on failure.
    /// The success path is the same; the cause is worked out only after a failure. Errors that
    /// <see cref="Apply(TheoremProver, MixedState, object, OperatorDef, Substitution?, ProtectionList, bool)"/> throws
    /// (an arity mismatch, a non-ground addition, a protection added while false) are still thrown.
    /// </summary>
    public static AppliedOperator? TryApply(TheoremProver prover, MixedState state, object taskBody, OperatorDef op,
        Substitution? inUnifier, ProtectionList protections, out ApplyFailure? failure, bool explanation = false) =>
        Apply(prover, state, taskBody, op, inUnifier, protections, explanation, diagnose: true, out failure);

    static AppliedOperator? Apply(TheoremProver prover, MixedState state, object taskBody, OperatorDef op,
        Substitution? inUnifier, ProtectionList protections, bool explanation, bool diagnose, out ApplyFailure? failure)
    {
        failure = null;
        // :79 (standardize operator): one renaming for every part of the operator.
        var std = Lisp.Iterate(Unifier.Standardize(Lisp.List(op.Head, op.Precondition, op.Delete, op.Add, op.Cost))).ToList();
        object head = std[0], preconditions = std[1], deletions = std[2], additions = std[3], costFun = std[4];

        // :87 arity check; the Lisp CERROR is fatal in a non-interactive run.
        if (Lisp.IsList(head) && Lisp.IsList(taskBody) && Lisp.Length(taskBody) != Lisp.Length(head))
            throw new ShopPlanningException(
                $"task arity mismatch: task {SExprPrinter.Prin1(taskBody)} does not match operator head {SExprPrinter.Prin1(op.Head)}");

        // :101 (unify head (apply-substitution task-body in-unifier))
        var unified = Unifier.Unify(head, Substitution.Apply(taskBody, inUnifier));
        if (unified is null)
        {
            if (diagnose) failure = new ApplyFailure.HeadMismatch(op.Head, Substitution.Apply(taskBody, inUnifier));
            return null;
        }
        // :112 (compose-substitutions operator-unifier in-unifier)
        var operatorUnifier = Substitution.Compose(Substitution.From(unified), inUnifier);

        // :115 preconditions: one satisfier only (:just-one t), no backtracking over bindings.
        Substitution? firstAnswer = null;
        if (!Lisp.IsNil(preconditions))
        {
            var pre = Substitution.Apply(preconditions, operatorUnifier);
            var pu = prover.FindSatisfiers(pre, state, Bindings.Empty, justOne: true);
            if (pu.Count == 0)
            {
                if (diagnose) failure = new ApplyFailure.PreconditionFailed(FirstFailing(prover, state, pre), pre);
                return null;
            }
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
                throw new ShopPlanningException($"Attempting to add non-ground literal {SExprPrinter.Prin1(a)} to state.");
            state.Add(a);
        }

        // :184 PROTECTION-OK, after the deletions and additions: a violated protection undoes them and fails.
        foreach (var p in protections1.Entries)
        {
            if (prover.FindSatisfiers(p.Atom, state, Bindings.Empty, justOne: true).Count == 0)
            {
                state.RetractTo(tag);
                if (diagnose) failure = new ApplyFailure.ProtectionViolated(p.Atom);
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

    static readonly Symbol And = Symbol.Intern("AND"), First = Symbol.Keyword("FIRST");

    /// <summary>
    /// The first conjunct of <paramref name="precondition"/> (which has no satisfier) whose conjunction with the ones
    /// before it has none, in the order the prover proves them. A precondition that is not a conjunction (a single
    /// literal, an OR, a NOT, ...) is its own first conjunct. Conjuncts: the elements of <c>(and ...)</c> or
    /// <c>(:first ...)</c>, or of SHOP3's implicit conjunction, a list of literals.
    /// </summary>
    static object FirstFailing(TheoremProver prover, MixedState state, object precondition)
    {
        var conjuncts = Conjuncts(precondition);
        for (int k = 1; k < conjuncts.Count; k++)
        {
            var prefix = Lisp.List([And, .. conjuncts.Take(k)]);
            if (prover.FindSatisfiers(prefix, state, Bindings.Empty, justOne: true).Count == 0) return conjuncts[k - 1];
        }
        return conjuncts[^1];
    }

    static List<object> Conjuncts(object precondition) => precondition switch
    {
        Cons { Car: var h, Cdr: var rest } when ReferenceEquals(h, And) || ReferenceEquals(h, First) =>
            Lisp.IsNil(rest) ? [precondition] : Lisp.Iterate(rest).ToList(),
        Cons { Car: Cons } => Lisp.Iterate(precondition).ToList(), // ((a ?x) (b ?x)): SHOP3's implicit AND
        _ => [precondition],
    };

    static bool IsProtection(object effect) => effect is Cons { Car: var h } && ReferenceEquals(h, Protection);

    static object Second(object x) => x is Cons { Cdr: Cons c } ? c.Car : Symbol.Nil;

    /// <summary>
    /// PROCESS-DELETE-LIST (:214) / PROCESS-ADD-LIST (:230) — the two are identical: FAIL entries are skipped,
    /// FORALL effects expand over all satisfiers of their condition, and every atom is added with
    /// <c>(shop-union (list atom) acc :test #'equal)</c> (:226/:227, :242/:243), which puts it in front and drops an
    /// EQUAL atom already collected — so the result is in reverse order.
    /// </summary>
    internal static List<object> ProcessEffectList(TheoremProver prover, MixedState state, object effects)
    {
        var acc = new UnionAccumulator();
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
                        acc.Add([e1]);
            }
            else acc.Add([e]);
        }
        return acc.ToList();
    }
}
