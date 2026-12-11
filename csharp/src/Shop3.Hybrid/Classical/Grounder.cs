using Shop3.Model;
using Shop3.Proving;
using Shop3.State;
using Shop3.Syntax;
using Shop3.Unification;

namespace Shop3.Hybrid.Classical;

/// <summary>
/// How does classical search read the domain's actions? <see cref="Compile"/> checks and compiles the declared actions
/// (<see cref="OperatorKind.Action"/>, spec 2026-12-11 §4.4) once, renamed with their precondition as a DNF; plain
/// operators are never compiled, though their effects still make predicates dynamic (<see cref="StaticAnalysis"/>).
/// <see cref="Satisfiers"/> and <see cref="Literals"/> are the proving helpers the lifted search, the goal projection
/// and the goal test share. Nothing is grounded ahead (ADR-027).
/// </summary>
internal static class Grounder
{
    static readonly Symbol And = Symbol.Intern("AND"), Forall = Symbol.Intern("FORALL"), Fail = Symbol.Intern("FAIL"),
        Protection = Symbol.Keyword("PROTECTION");

    /// <summary>An action renamed once: head, precondition DNF and effects share its variables.</summary>
    internal sealed record LiftedOperator(int Order, object Head, IReadOnlyList<LiftedConjunction> Dnf, object Delete, object Add);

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
        new($"classical search cannot compile action {SExprPrinter.Prin1(op.Head)}: {why}");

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

    static object Ground(object atom) => Unifier.IsGround(atom) ? atom
        : throw new ClassicalSolverException($"the literal {SExprPrinter.Prin1(atom)} stays non-ground after grounding");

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
