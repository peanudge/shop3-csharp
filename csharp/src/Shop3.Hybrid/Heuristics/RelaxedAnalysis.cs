using Shop3.Model;
using Shop3.Proving;
using Shop3.State;
using Shop3.Syntax;
using Shop3.Unification;

namespace Shop3.Hybrid.Heuristics;

/// <summary>
/// What the delete relaxation says about a goal from a state (design spec 2026-12-09, "완화 분석").
/// <see cref="PlanLength"/> is the number of distinct actions in the extracted relaxed plan (h_FF), or null when the
/// relaxed state never satisfied the goal. <see cref="ProvenUnreachable"/> is true only when the relaxation is a sound
/// over-approximation and it reached a fixpoint without satisfying the goal: then no sequence of operators reaches it.
/// </summary>
internal sealed record RelaxedEstimate(int? PlanLength, bool ProvenUnreachable)
{
    public static readonly RelaxedEstimate Unknown = new(null, false);
}

/// <summary>
/// Delete-relaxation reachability over every operator of a domain (design spec 2026-12-09). From a state, each layer
/// applies every operator whose relaxed precondition holds in the relaxed state, adding its add effects and ignoring
/// its deletes, until the relaxed goal holds, nothing new is added, or a limit is reached. The relaxed formulas only
/// ever hold more often than the originals, so "never holds" is a proof of unreachability, unless the analysis met
/// something it cannot over-approximate (see <see cref="Relax"/>, <see cref="IsMonotone"/>). Works on its own
/// <see cref="MixedState"/>: the search state is only read (ADR-010). One instance per domain and reducer.
/// </summary>
internal sealed class RelaxedAnalysis
{
    internal const int MaxLayers = 64;
    internal const int MaxNewAtoms = 10_000;

    static readonly Symbol And = Symbol.Intern("AND"), Or = Symbol.Intern("OR"), Not = Symbol.Intern("NOT"),
        Imply = Symbol.Intern("IMPLY"), Forall = Symbol.Intern("FORALL"), Exists = Symbol.Intern("EXISTS"),
        Cut = Symbol.Intern("%CUT%"), Setof = Symbol.Intern("SETOF"), Bagof = Symbol.Intern("BAGOF"),
        Call = Symbol.Intern("CALL"), EvalOp = Symbol.Intern("EVAL"), Assign = Symbol.Intern("ASSIGN"),
        AssignStar = Symbol.Intern("ASSIGN*"), Enforce = Symbol.Intern("ENFORCE"), Fail = Symbol.Intern("FAIL"),
        External = Symbol.Keyword("EXTERNAL"), First = Symbol.Keyword("FIRST"), SortBy = Symbol.Keyword("SORT-BY"),
        Random = Symbol.Keyword("RANDOM"), Protection = Symbol.Keyword("PROTECTION"),
        SortByPlain = Symbol.Intern("SORT-BY");

    /// <summary>Symbols whose meaning is not monotone in the state: a bigger state can make the formula false.</summary>
    static readonly HashSet<Symbol> NonMonotone = [Not, Imply, Forall, Setof, Bagof, Cut, First, Random, SortBy, SortByPlain];

    static readonly object True = Lisp.List(And);

    sealed record RelaxedOperator(object Head, object? Precondition, object Add);

    sealed record Achiever(string Action, List<object> Supports);

    readonly List<RelaxedOperator> operators = [];
    readonly bool sound;

    public RelaxedAnalysis(Domain domain)
    {
        // Every operator, internal ones and those outside HybridOptions.Operators included: goal methods and the
        // tasks around a goal task may apply them.
        foreach (var op in domain.Operators.Values)
            operators.Add(new RelaxedOperator(op.Head, Relax(op.Precondition), op.Add));
        // The prover proves axioms with their own bodies, unrelaxed: only monotone bodies keep the relaxation sound.
        sound = domain.AxiomPredicates.All(p => domain.AxiomsFor(p).All(a => a.Branches.All(b => IsMonotone(b.Body))));
    }

    /// <summary>The relaxed estimate of <paramref name="goal"/> from <paramref name="state"/>, which is left unchanged.</summary>
    public RelaxedEstimate Estimate(TheoremProver prover, MixedState state, object goal)
    {
        var relaxedGoal = Relax(goal);
        if (relaxedGoal is null) return RelaxedEstimate.Unknown;
        bool proof = sound;

        var relaxed = new MixedState(state.Atoms());
        var achievers = new Dictionary<string, Achiever>(StringComparer.Ordinal);
        int added = 0;
        for (int layer = 0; ; layer++)
        {
            var goalSatisfiers = prover.FindSatisfiers(relaxedGoal, relaxed, Bindings.Empty, justOne: true);
            if (goalSatisfiers.Count > 0)
                return new RelaxedEstimate(PlanLength(Supports(relaxedGoal, goalSatisfiers[0], relaxed), achievers), false);
            if (layer == MaxLayers) return RelaxedEstimate.Unknown;

            // One layer: every operator against the relaxed state at the start of the layer.
            var newAtoms = new List<object>();
            foreach (var op in operators)
            {
                if (op.Precondition is null) { proof = false; continue; }
                IReadOnlyList<Bindings> satisfiers = Lisp.IsNil(op.Precondition)
                    ? [Bindings.Empty]
                    : prover.FindSatisfiers(op.Precondition, relaxed, Bindings.Empty, justOne: false);
                foreach (var b in satisfiers)
                {
                    Achiever? achiever = null;
                    foreach (var atom in AddEffects(prover, relaxed, op.Add, b, ref proof))
                    {
                        if (relaxed.Contains(atom)) continue;
                        var key = SExprPrinter.Prin1(atom);
                        if (achievers.ContainsKey(key)) continue;
                        achiever ??= new Achiever(
                            SExprPrinter.Prin1(Unifier.Substitute(op.Head, b)),
                            Lisp.IsNil(op.Precondition) ? [] : Supports(op.Precondition, b, relaxed));
                        achievers.Add(key, achiever);
                        newAtoms.Add(atom);
                    }
                }
            }
            if (newAtoms.Count == 0) return new RelaxedEstimate(null, proof);
            added += newAtoms.Count;
            if (added > MaxNewAtoms) return RelaxedEstimate.Unknown;
            foreach (var atom in newAtoms) relaxed.Add(atom);
        }
    }

    /// <summary>
    /// The ground atoms an operator adds under <paramref name="b"/>: FAIL and protection entries are skipped, FORALL
    /// effects expand over the satisfiers of their relaxed condition. A non-ground atom could be any atom, so it is
    /// left out and clears <paramref name="proof"/>; so does a FORALL condition the relaxation cannot handle.
    /// </summary>
    static List<object> AddEffects(TheoremProver prover, MixedState relaxed, object add, Bindings b, ref bool proof)
    {
        var result = new List<object>();
        foreach (var effect in Lisp.Iterate(add))
        {
            if (ReferenceEquals(effect, Fail) || effect is not Cons c) continue;
            if (ReferenceEquals(c.Car, Protection)) continue;
            if (ReferenceEquals(c.Car, Forall))
            {
                var parts = Lisp.Iterate(c).ToList();
                object bounds = parts.Count > 2 ? parts[2] : Symbol.Nil, body = parts.Count > 3 ? parts[3] : Symbol.Nil;
                var relaxedBounds = Relax(Unifier.Substitute(bounds, b));
                if (relaxedBounds is null) { proof = false; continue; }
                IReadOnlyList<Bindings> inner = Lisp.IsNil(relaxedBounds)
                    ? [Bindings.Empty]
                    : prover.FindSatisfiers(relaxedBounds, relaxed, Bindings.Empty, justOne: false);
                foreach (var m in inner)
                    foreach (var e in Lisp.Iterate(Unifier.Substitute(Unifier.Substitute(body, b), m)))
                        Collect(e, result, ref proof);
            }
            else Collect(Unifier.Substitute(effect, b), result, ref proof);
        }
        return result;
    }

    static void Collect(object atom, List<object> result, ref bool proof)
    {
        if (Unifier.IsGround(atom)) result.Add(atom);
        else proof = false;
    }

    /// <summary>
    /// FF's relaxed plan extraction: from the goal's supporting atoms back through each atom's first achiever and its
    /// precondition's atoms. The plan length is the number of distinct actions met. Atoms of the starting state (and
    /// atoms proved through axioms) have no achiever and cost nothing.
    /// </summary>
    static int PlanLength(List<object> goalAtoms, Dictionary<string, Achiever> achievers)
    {
        var actions = new HashSet<string>(StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var pending = new Stack<object>(goalAtoms);
        while (pending.Count > 0)
        {
            var key = SExprPrinter.Prin1(pending.Pop());
            if (!seen.Add(key) || !achievers.TryGetValue(key, out var achiever)) continue;
            if (!actions.Add(achiever.Action)) continue;
            foreach (var s in achiever.Supports) pending.Push(s);
        }
        return actions.Count;
    }

    /// <summary>
    /// The ground atoms of relaxed formula <paramref name="formula"/> under <paramref name="b"/> that hold in
    /// <paramref name="relaxed"/>: the atoms that support the satisfier. Atoms of every disjunct of an OR that hold are
    /// included; atoms under CALL, EVAL and ASSIGN are not atoms of the state.
    /// </summary>
    static List<object> Supports(object formula, Bindings b, MixedState relaxed)
    {
        var result = new List<object>();
        Walk(Unifier.Substitute(formula, b));
        return result;

        void Walk(object f)
        {
            if (f is not Cons c) return;
            if (Lisp.IsList(c.Car)) { foreach (var g in Lisp.Iterate(f)) Walk(g); return; }
            if (c.Car is Symbol s)
            {
                if (ReferenceEquals(s, And) || ReferenceEquals(s, Or)) { foreach (var g in Lisp.Iterate(c.Cdr)) Walk(g); return; }
                if (ReferenceEquals(s, Exists) || ReferenceEquals(s, Call) || ReferenceEquals(s, EvalOp)
                    || ReferenceEquals(s, Assign) || ReferenceEquals(s, AssignStar)) return;
            }
            if (Unifier.IsGround(f) && relaxed.Contains(f)) result.Add(f);
        }
    }

    /// <summary>
    /// A formula that holds whenever <paramref name="formula"/> holds, in any state with at least the same atoms, with
    /// the same bindings or more (design spec, the relaxation table); null when there is none this class can write
    /// (SETOF, BAGOF). NOT, IMPLY, FORALL and cut become true; query prefixes are dropped; CALL, EVAL and ASSIGN do not
    /// depend on the state and stay.
    /// </summary>
    internal static object? Relax(object formula)
    {
        if (Lisp.IsNil(formula) || formula is not Cons c) return formula;
        if (Lisp.IsList(c.Car)) return RelaxAll(And, formula); // a list of goals is an implicit AND
        if (c.Car is not Symbol s) return formula;
        if (ReferenceEquals(s, And) || ReferenceEquals(s, Or)) return RelaxAll(s, c.Cdr);
        if (ReferenceEquals(s, Not) || ReferenceEquals(s, Imply) || ReferenceEquals(s, Forall) || ReferenceEquals(s, Cut))
            return True;
        if (ReferenceEquals(s, Setof) || ReferenceEquals(s, Bagof)) return null;
        if (ReferenceEquals(s, Exists))
        {
            // (exists vars bounds conditions)
            var parts = Lisp.Iterate(formula).ToList();
            if (parts.Count != 4) return formula;
            var bounds = Relax(parts[2]);
            var conditions = Relax(parts[3]);
            return bounds is null || conditions is null ? null : Lisp.List(Exists, parts[1], bounds, conditions);
        }
        if (ReferenceEquals(s, External) || ReferenceEquals(s, First)) return RelaxAll(And, c.Cdr);
        if (ReferenceEquals(s, Enforce)) return c.Cdr is Cons { Car: var clause } ? Relax(Lisp.List(clause)) : True;
        if (ReferenceEquals(s, SortBy) || ReferenceEquals(s, Random))
            return Relax(Lisp.Iterate(formula).Last());
        return formula; // an atom, or CALL / EVAL / ASSIGN / ASSIGN*
    }

    static object? RelaxAll(Symbol connective, object goals)
    {
        var relaxed = new List<object> { connective };
        foreach (var g in Lisp.Iterate(goals))
        {
            var r = Relax(g);
            if (r is null) return null;
            relaxed.Add(r);
        }
        return Lisp.List([.. relaxed]);
    }

    /// <summary>
    /// Conservatively, whether <paramref name="formula"/> can only become true, never false, when atoms are added:
    /// false when any non-monotone symbol appears anywhere in it.
    /// </summary>
    internal static bool IsMonotone(object formula) => formula switch
    {
        Symbol s => !NonMonotone.Contains(s),
        Cons c => IsMonotone(c.Car) && IsMonotone(c.Cdr),
        _ => true,
    };
}
