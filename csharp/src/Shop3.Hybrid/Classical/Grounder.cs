using Shop3.Model;
using Shop3.Proving;
using Shop3.State;
using Shop3.Syntax;
using Shop3.Unification;

namespace Shop3.Hybrid.Classical;

/// <summary>
/// Which ground actions can ever happen from this state? Grounds the allowed operators the way Fast Downward does
/// (design spec 2026-12-10, 4.2): a delete-relaxed fixpoint from the state decides which atoms are reachable, and each
/// operator's satisfiers in that fixpoint are its ground actions. Static predicates act as types: they are checked
/// once here and never appear in an action. Each action's effect on dynamic atoms is what
/// <c>OperatorApplication</c> does for the same satisfier: deletes, then adds.
/// </summary>
internal static class Grounder
{
    static readonly Symbol And = Symbol.Intern("AND"), Forall = Symbol.Intern("FORALL"), Fail = Symbol.Intern("FAIL"),
        Protection = Symbol.Keyword("PROTECTION");

    /// <summary>An operator renamed once: head, precondition DNF and effects share its variables.</summary>
    sealed record LiftedOperator(int Order, object Head, IReadOnlyList<LiftedConjunction> Dnf, object Delete, object Add);

    internal sealed class Fallback(FallbackReason reason) : Exception
    {
        public FallbackReason Reason { get; } = reason;
    }

    /// <summary>
    /// The ground actions of the allowed operators (<paramref name="allowed"/> null: every operator whose name does not
    /// start with <c>!!</c>) reachable from <paramref name="state"/>, which is only read. Null, with the reason, when
    /// an operator cannot be grounded or a limit of <see cref="ClassicalLimits"/> is exceeded.
    /// <paramref name="checkLimits"/> is called once per operator in every pass.
    /// </summary>
    public static Grounding? TryGround(Domain domain, StaticAnalysis statics, TheoremProver prover, MixedState state,
        IReadOnlySet<Symbol>? allowed, Action checkLimits, out FallbackReason reason)
    {
        try
        {
            var operators = Compile(domain, statics, allowed);
            var atoms = new AtomTable();
            var closure = Closure(operators, statics, prover, state, atoms, checkLimits);
            var actions = Actions(operators, statics, prover, closure, atoms, checkLimits);
            reason = FallbackReason.None;
            return new Grounding(atoms, actions, closure);
        }
        catch (Fallback f)
        {
            reason = f.Reason;
            return null;
        }
    }

    /// <summary>
    /// Can the allowed operators be compiled at all? False is a verdict on the domain, true of every state; true does
    /// not promise a grounding (a state may still exceed a limit or leave an effect non-ground).
    /// </summary>
    public static bool CanCompile(Domain domain, StaticAnalysis statics, IReadOnlySet<Symbol>? allowed)
    {
        try
        {
            Compile(domain, statics, allowed);
            return true;
        }
        catch (Fallback)
        {
            return false;
        }
    }

    static List<LiftedOperator> Compile(Domain domain, StaticAnalysis statics, IReadOnlySet<Symbol>? allowed)
    {
        var result = new List<LiftedOperator>();
        int order = -1;
        // Domain.Operators enumerates last-defined first (see ActionCandidates.InDefinitionOrder).
        foreach (var (name, op) in domain.Operators.Reverse())
        {
            order++;
            if (name.Name.StartsWith("!!", StringComparison.Ordinal)) continue;
            if (allowed is not null && !allowed.Contains(name)) continue;
            // One renaming for head, precondition and effects, so the precondition's bindings apply to all of them.
            var std = Lisp.Iterate(Unifier.Standardize(Lisp.List(op.Head, op.Precondition, op.Delete, op.Add))).ToList();
            // The planner binds the head's variables from the task before it proves the precondition.
            var headVariables = Variables(std[0]).ToHashSet();
            if (!FormulaCompiler.TryToDnf(std[1], statics, out var dnf, headVariables)) throw NotGroundable();
            CheckEffects(std[2], statics);
            CheckEffects(std[3], statics);
            result.Add(new LiftedOperator(order, std[0], dnf, std[2], std[3]));
        }
        return result;
    }

    /// <summary>Effects must be atoms, or FORALL effects whose condition is static atoms and whose body is atoms.</summary>
    static void CheckEffects(object effects, StaticAnalysis statics)
    {
        foreach (var e in Lisp.Iterate(effects))
        {
            if (IsSkipped(e)) continue;
            if (e is Cons { Car: var f } && ReferenceEquals(f, Forall))
            {
                var parts = Lisp.Iterate(e).ToList();
                if (parts.Count != 4) throw NotGroundable();
                if (!FormulaCompiler.TryToDnf(parts[2], statics, out var bounds)
                    || bounds is not [{ Negative: [], Foralls: [] } b]
                    || !b.Positive.All(a => a is Cons { Car: Symbol s } && statics.IsStatic(s)))
                    throw NotGroundable();
                if (!Lisp.Iterate(parts[3]).All(IsAtom)) throw NotGroundable();
            }
            else if (!IsAtom(e)) throw NotGroundable();
        }
    }

    static IEnumerable<Symbol> Variables(object x) => x switch
    {
        Symbol { IsVariable: true } v => [v],
        Cons c => Variables(c.Car).Concat(Variables(c.Cdr)),
        _ => [],
    };

    /// <summary>FAIL and <c>(:protection a)</c> entries do not change the state's atoms.</summary>
    static bool IsSkipped(object effect) =>
        ReferenceEquals(effect, Fail) || effect is Cons { Car: var p } && ReferenceEquals(p, Protection);

    static bool IsAtom(object x) =>
        x is Cons { Car: Symbol { IsVariable: false } s } && !ReferenceEquals(s, Forall) && !ReferenceEquals(s, Protection);

    static Fallback NotGroundable() => new(FallbackReason.OperatorNotGroundable);

    static bool IsDynamic(object atom, StaticAnalysis statics) => atom is Cons { Car: Symbol p } && !statics.IsStatic(p);

    internal static IReadOnlyList<Bindings> Satisfiers(TheoremProver prover, object formula, MixedState closure) =>
        Lisp.IsNil(formula) ? [Bindings.Empty] : prover.FindSatisfiers(formula, closure, Bindings.Empty, justOne: false);

    internal static IReadOnlyList<Bindings> Satisfiers(TheoremProver prover, IReadOnlyList<object> positives, MixedState closure) =>
        Satisfiers(prover, positives.Count == 0 ? Symbol.Nil : Lisp.List([And, .. positives]), closure);

    /// <summary>
    /// The delete relaxation: from the state, add every add effect of every operator whose positive literals hold,
    /// ignoring deletes and negative literals, until nothing new is added.
    /// </summary>
    static MixedState Closure(List<LiftedOperator> operators, StaticAnalysis statics, TheoremProver prover,
        MixedState state, AtomTable atoms, Action checkLimits)
    {
        var closure = new MixedState(state.Atoms());
        foreach (var atom in state.Atoms())
            if (IsDynamic(atom, statics)) atoms.GetOrAdd(atom);
        CheckAtomLimit(atoms);

        for (bool changed = true; changed;)
        {
            changed = false;
            foreach (var op in operators)
            {
                checkLimits();
                foreach (var conjunction in op.Dnf)
                    foreach (var b in Satisfiers(prover, conjunction.Positive, closure))
                    {
                        if (!Unifier.IsGround(Unifier.Substitute(op.Head, b))) continue;
                        foreach (var atom in Effects(op.Add, b, prover, closure))
                        {
                            if (closure.Contains(atom)) continue;
                            closure.Add(atom);
                            atoms.GetOrAdd(atom);
                            CheckAtomLimit(atoms);
                            changed = true;
                        }
                    }
            }
        }
        return closure;
    }

    static void CheckAtomLimit(AtomTable atoms)
    {
        if (atoms.Count > ClassicalLimits.MaxDynamicAtoms) throw new Fallback(FallbackReason.TooLarge);
    }

    /// <summary>
    /// The ground atoms of an effect list under <paramref name="b"/>, expanded as <c>OperatorApplication</c> does: FAIL
    /// and protection entries are skipped, and a FORALL effect contributes its body once per satisfier of its
    /// condition. The condition is static, so its satisfiers in the closure are those in any reachable state.
    /// </summary>
    static List<object> Effects(object effects, Bindings b, TheoremProver prover, MixedState closure)
    {
        var result = new List<object>();
        foreach (var e in Lisp.Iterate(effects))
        {
            if (IsSkipped(e)) continue;
            if (e is Cons { Car: var f } && ReferenceEquals(f, Forall))
            {
                var parts = Lisp.Iterate(e).ToList();
                var body = Unifier.Substitute(parts[3], b);
                foreach (var m in Satisfiers(prover, Unifier.Substitute(parts[2], b), closure))
                    foreach (var atom in Lisp.Iterate(Unifier.Substitute(body, m)))
                        result.Add(Ground(atom));
            }
            else result.Add(Ground(Unifier.Substitute(e, b)));
        }
        return result;
    }

    static object Ground(object atom) => Unifier.IsGround(atom) ? atom : throw NotGroundable();

    static List<GroundAction> Actions(List<LiftedOperator> operators, StaticAnalysis statics, TheoremProver prover,
        MixedState closure, AtomTable atoms, Action checkLimits)
    {
        var result = new List<GroundAction>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var op in operators)
        {
            checkLimits();
            foreach (var conjunction in op.Dnf)
                foreach (var b in Satisfiers(prover, conjunction.Positive, closure))
                {
                    var head = Unifier.Substitute(op.Head, b);
                    if (!Unifier.IsGround(head)) continue;
                    var pre = new SortedSet<int>();
                    var neg = new SortedSet<int>();
                    if (!Literals(conjunction, x => Unifier.Substitute(x, b), proven: true, pre, neg, statics, prover, closure, atoms)) continue;

                    // A deleted atom outside the closure is never in a reachable state: deleting it changes nothing.
                    var del = new SortedSet<int>();
                    foreach (var atom in Effects(op.Delete, b, prover, closure))
                        if (atoms.TryGet(atom, out var id)) del.Add(id);
                    var add = new SortedSet<int>(Effects(op.Add, b, prover, closure).Select(atoms.GetOrAdd));

                    var key = $"{SExprPrinter.Prin1(head)}|{string.Join(",", pre)}|{string.Join(",", neg)}"
                        + $"|{string.Join(",", del)}|{string.Join(",", add)}";
                    if (!seen.Add(key)) continue;
                    result.Add(new GroundAction(head, op.Order, [.. pre], [.. neg], [.. del], [.. add]));
                    if (result.Count > ClassicalLimits.MaxGroundActions) throw new Fallback(FallbackReason.TooLarge);
                }
        }
        return result;
    }

    /// <summary>
    /// Collects the dynamic literals of a conjunction (FORALLs expanded over their static bounds) as ids. False when
    /// a static literal rules it out or a positive dynamic atom is unreachable. With proven, the positive literals
    /// are known to hold already (the satisfier proved them). A negative dynamic atom outside the closure is omitted.
    /// </summary>
    internal static bool Literals(LiftedConjunction c, Func<object, object> substitute, bool proven, SortedSet<int> pre,
        SortedSet<int> neg, StaticAnalysis statics, TheoremProver prover, MixedState closure, AtomTable atoms)
    {
        foreach (var p in c.Positive)
        {
            var atom = Ground(substitute(p));
            if (!IsDynamic(atom, statics))
            {
                if (!proven && !Holds(atom)) return false;
            }
            else if (atoms.TryGet(atom, out var id)) pre.Add(id);
            else return false;
        }
        foreach (var n in c.Negative)
        {
            var atom = Ground(substitute(n));
            if (!IsDynamic(atom, statics))
            {
                if (Holds(atom)) return false;
            }
            // A dynamic atom outside the closure never holds, so its negation always does.
            else if (atoms.TryGet(atom, out var id)) neg.Add(id);
        }
        foreach (var f in c.Foralls)
            foreach (var m in Satisfiers(prover, substitute(f.Bounds), closure))
                if (!Literals(f.Body, x => Unifier.Substitute(substitute(x), m), proven: false, pre, neg,
                        statics, prover, closure, atoms)) return false;
        return true;

        bool Holds(object atom) => prover.FindSatisfiers(atom, closure, Bindings.Empty, justOne: true).Count > 0;
    }
}
