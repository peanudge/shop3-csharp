using Shop3.Model;
using Shop3.Proving;
using Shop3.State;
using Shop3.Syntax;
using Shop3.Unification;

namespace Shop3.Hybrid.Classical;

/// <summary>
/// Which ground actions can ever happen from this state? Grounds the domain's declared actions
/// (<see cref="OperatorKind.Action"/>, spec 2026-12-11 §4.4) the way Fast Downward does (design spec 2026-12-10, 4.2):
/// a delete-relaxed fixpoint from the state decides which atoms are reachable, and each action's satisfiers in that
/// fixpoint are its ground actions. Plain operators are never grounded, though their effects still make predicates
/// dynamic (<see cref="StaticAnalysis"/>). Static predicates act as types: they are checked once here and never appear
/// in a ground action. Each ground action's effect on dynamic atoms is what <c>OperatorApplication</c> does for the
/// same satisfier: deletes, then adds.
/// </summary>
internal static class Grounder
{
    static readonly Symbol And = Symbol.Intern("AND"), Forall = Symbol.Intern("FORALL"), Fail = Symbol.Intern("FAIL"),
        Protection = Symbol.Keyword("PROTECTION");

    /// <summary>An action renamed once: head, precondition DNF and effects share its variables.</summary>
    internal sealed record LiftedOperator(int Order, object Head, IReadOnlyList<LiftedConjunction> Dnf, object Delete, object Add);

    /// <summary>
    /// The ground actions of <paramref name="actions"/> (from <see cref="Compile"/>) reachable from
    /// <paramref name="state"/>, which is only read. Throws <see cref="ClassicalSolverException"/> when a head or an
    /// effect is left non-ground or a limit of <paramref name="limits"/> is exceeded.
    /// <paramref name="checkLimits"/> is called once per action in every pass.
    /// </summary>
    public static Grounding Ground(IReadOnlyList<LiftedOperator> actions, StaticAnalysis statics, TheoremProver prover,
        MixedState state, ClassicalLimits limits, Action checkLimits)
    {
        var atoms = new AtomTable();
        var closure = Closure(actions, statics, prover, state, atoms, limits, checkLimits);
        var ground = Actions(actions, statics, prover, closure, atoms, limits, checkLimits);
        return new Grounding(atoms, ground, closure);
    }

    /// <summary>
    /// The domain's actions, compiled once: a verdict on the domain, true of every state. Throws
    /// <see cref="ClassicalSolverException"/> naming the first action the solver cannot compile and why (spec §4.3 R3b,
    /// R4). Plain operators and internal operators (<c>!!</c>) are skipped; a domain with no actions gives none.
    /// </summary>
    public static IReadOnlyList<LiftedOperator> Compile(Domain domain, StaticAnalysis statics)
    {
        var result = new List<LiftedOperator>();
        int order = -1;
        // Domain.Operators enumerates last-defined first; reversed, it is definition order.
        foreach (var (name, op) in domain.Operators.Reverse())
        {
            order++;
            if (op.Kind != OperatorKind.Action || name.Name.StartsWith("!!", StringComparison.Ordinal)) continue;
            // One renaming for head, precondition and effects, so the precondition's bindings apply to all of them.
            var std = Lisp.Iterate(Unifier.Standardize(Lisp.List(op.Head, op.Precondition, op.Delete, op.Add))).ToList();
            // The planner binds the head's variables from the task before it proves the precondition.
            var headVariables = Variables(std[0]).ToHashSet();
            if (!FormulaCompiler.TryToDnf(std[1], statics, out var dnf, headVariables))
                throw NotCompilable(op, PreconditionProblem(op.Precondition, statics));
            CheckEffects(op, std[2], statics);
            CheckEffects(op, std[3], statics);
            result.Add(new LiftedOperator(order, std[0], dnf, std[2], std[3]));
        }
        return result;
    }

    /// <summary>Why the precondition does not compile, as precisely as the cheap checks can tell.</summary>
    static string PreconditionProblem(object precondition, StaticAnalysis statics)
    {
        var dynamicAxioms = Predicates(precondition).Where(p => statics.IsAxiom(p) && !statics.IsStaticAxiom(p))
            .Distinct().Select(p => p.Name).ToList();
        if (dynamicAxioms.Count > 0)
            return $"its precondition uses the dynamic axiom {string.Join(", ", dynamicAxioms)}: an action effect or "
                + "a changing predicate defines it, so it cannot be fixed before the search";
        return "its precondition cannot be compiled (a FORALL whose bounds are not static facts, or a negative literal "
            + "whose variables no earlier positive atom binds)";
    }

    static IEnumerable<Symbol> Predicates(object formula) => formula switch
    {
        Cons { Car: Symbol p } c => Lisp.Iterate(c.Cdr).SelectMany(Predicates).Prepend(p),
        Cons c => Lisp.Iterate(c).SelectMany(Predicates),
        _ => [],
    };

    static ClassicalSolverException NotCompilable(OperatorDef op, string why) =>
        new($"the classical solver cannot compile action {SExprPrinter.Prin1(op.Head)}: {why}");

    /// <summary>Effects must be atoms, or FORALL effects whose condition is static atoms and whose body is atoms.</summary>
    static void CheckEffects(OperatorDef op, object effects, StaticAnalysis statics)
    {
        foreach (var e in Lisp.Iterate(effects))
        {
            if (IsSkipped(e)) continue;
            if (e is Cons { Car: var f } && ReferenceEquals(f, Forall))
            {
                var parts = Lisp.Iterate(e).ToList();
                if (parts.Count != 4) throw NotCompilable(op, $"ill-formed FORALL effect {SExprPrinter.Prin1(e)}");
                if (!FormulaCompiler.TryToDnf(parts[2], statics, out var bounds)
                    || bounds is not [{ Negative: [], Foralls: [] } b]
                    || !b.Positive.All(a => a is Cons { Car: Symbol s } && statics.IsStatic(s)))
                    throw NotCompilable(op, $"the bounds of the FORALL effect {SExprPrinter.Prin1(e)} are not static facts");
                if (!Lisp.Iterate(parts[3]).All(IsAtom))
                    throw NotCompilable(op, $"the FORALL effect {SExprPrinter.Prin1(e)} contains something other than atoms");
            }
            else if (!IsAtom(e)) throw NotCompilable(op, $"the effect {SExprPrinter.Prin1(e)} is not an atom");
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

    static bool IsDynamic(object atom, StaticAnalysis statics) => atom is Cons { Car: Symbol p } && !statics.IsStatic(p);

    internal static IReadOnlyList<Bindings> Satisfiers(TheoremProver prover, object formula, MixedState closure) =>
        Lisp.IsNil(formula) ? [Bindings.Empty] : prover.FindSatisfiers(formula, closure, Bindings.Empty, justOne: false);

    internal static IReadOnlyList<Bindings> Satisfiers(TheoremProver prover, IReadOnlyList<object> positives, MixedState closure) =>
        Satisfiers(prover, positives.Count == 0 ? Symbol.Nil : Lisp.List([And, .. positives]), closure);

    /// <summary>
    /// The delete relaxation: from the state, add every add effect of every operator whose positive literals hold,
    /// ignoring deletes and negative literals, until nothing new is added.
    /// </summary>
    static MixedState Closure(IReadOnlyList<LiftedOperator> operators, StaticAnalysis statics, TheoremProver prover,
        MixedState state, AtomTable atoms, ClassicalLimits limits, Action checkLimits)
    {
        var closure = new MixedState(state.Atoms());
        foreach (var atom in state.Atoms())
            if (IsDynamic(atom, statics)) atoms.GetOrAdd(atom);
        CheckAtomLimit(atoms, limits);

        for (bool changed = true; changed;)
        {
            changed = false;
            foreach (var op in operators)
            {
                checkLimits();
                foreach (var conjunction in op.Dnf)
                    foreach (var b in Satisfiers(prover, conjunction.Positive, closure))
                    {
                        GroundHead(op, b);
                        foreach (var atom in Effects(op.Add, b, prover, closure))
                        {
                            if (closure.Contains(atom)) continue;
                            closure.Add(atom);
                            atoms.GetOrAdd(atom);
                            CheckAtomLimit(atoms, limits);
                            changed = true;
                        }
                    }
            }
        }
        return closure;
    }

    static void CheckAtomLimit(AtomTable atoms, ClassicalLimits limits)
    {
        if (atoms.Count > limits.MaxDynamicAtoms)
            throw new ClassicalSolverException(
                $"the grounding has more than {limits.MaxDynamicAtoms} reachable dynamic atoms (ClassicalLimits)");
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

    /// <summary>
    /// The action's head under <paramref name="b"/>. R2 makes every parameter occur in a positive precondition atom,
    /// so a satisfier always binds the head; a non-ground head is a solver bug, reported instead of dropped.
    /// </summary>
    static object GroundHead(LiftedOperator op, Bindings b)
    {
        var head = Unifier.Substitute(op.Head, b);
        return Unifier.IsGround(head) ? head
            : throw new ClassicalSolverException(
                $"the action head {SExprPrinter.Prin1(op.Head)} stays non-ground after grounding: {SExprPrinter.Prin1(head)}");
    }

    static object Ground(object atom) => Unifier.IsGround(atom) ? atom
        : throw new ClassicalSolverException($"the literal {SExprPrinter.Prin1(atom)} stays non-ground after grounding");

    static List<GroundAction> Actions(IReadOnlyList<LiftedOperator> operators, StaticAnalysis statics, TheoremProver prover,
        MixedState closure, AtomTable atoms, ClassicalLimits limits, Action checkLimits)
    {
        var result = new List<GroundAction>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var op in operators)
        {
            checkLimits();
            foreach (var conjunction in op.Dnf)
                foreach (var b in Satisfiers(prover, conjunction.Positive, closure))
                {
                    var head = GroundHead(op, b);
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
                    if (result.Count > limits.MaxGroundActions)
                        throw new ClassicalSolverException(
                            $"the grounding has more than {limits.MaxGroundActions} ground actions (ClassicalLimits)");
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
