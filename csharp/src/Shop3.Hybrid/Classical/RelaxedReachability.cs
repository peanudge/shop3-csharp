using Shop3.Planning;
using Shop3.Proving;
using Shop3.State;
using Shop3.Syntax;
using Shop3.Unification;

namespace Shop3.Hybrid.Classical;

/// <summary>What the relaxed reachability check concluded (spec 2026-12-11 lifted classical search §5.6).</summary>
internal enum Reachability
{
    /// <summary>Some goal conjunction's positive literals all hold in the relaxed closure: search.</summary>
    Reachable,
    /// <summary>The relaxed closure stopped growing without reaching the goal: no plan exists, do not search.</summary>
    Unreachable,
    /// <summary>The closure outgrew <see cref="ClassicalLimits.MaxReachabilityAtoms"/> first: search anyway.</summary>
    Unknown,
}

/// <summary>
/// Can the goal be reached at all? Grows the delete relaxation of the start state layer by layer (spec 2026-12-11
/// lifted classical search §5.6, ADR-027): each layer proves every action's positive literals (in
/// <see cref="JoinOrder"/>) against the closure, joined over an argument index of it that grows at each layer's end
/// (<see cref="IndexedJoin"/>, ADR-033), or by the prover when a conjunction has an atom the index cannot answer (an
/// axiom's). Each layer expands the add effects (FORALL effects over their condition's satisfiers, as
/// <see cref="OperatorApplication.ProcessEffectList"/> does) and adds the atoms the closure lacked at the layer's end;
/// that set does not depend on the satisfiers' order, so neither does the verdict. Deletes, negative literals and
/// precondition FORALLs are ignored, as in any delete relaxation, so "unreachable" is a proof and "reachable" only a
/// hint.
/// </summary>
/// <remarks>
/// Semi-naive at the conjunction level: after the first layer, a conjunction is proved again only when one of its
/// positive literals' predicates gained atoms in the previous layer. The closure only grows, so a conjunction none of
/// whose predicates changed has the same satisfiers as before and adds nothing new; the answer equals the naive one.
/// Before each layer, <see cref="Lookahead"/> asks whether that layer would reach a goal conjunction that is ground, or
/// ground once its static literals are bound, with one bound proof per goal atom; if so the check answers "reachable" without the layer's full join (in the rack lab, the
/// goal layer's join is the largest by far). Either shortcut can only change an "unknown" into a "reachable" (the
/// budget is never hit by a layer that is skipped); reachable and unreachable verdicts stay those of the naive check.
/// </remarks>
internal static class RelaxedReachability
{
    static readonly Symbol And = Symbol.Intern("AND"), Protection = Symbol.Keyword("PROTECTION");

    /// <summary>
    /// One precondition conjunction: compiled for the index (<see cref="Join"/>), else its positive literals as one
    /// join-ordered formula for the prover; and their predicates.
    /// </summary>
    sealed record Conjunction(IndexedJoin? Join, object Formula, Symbol[] Predicates, bool AlwaysProve);

    /// <summary>
    /// The verdict for <paramref name="goalDnf"/> from <paramref name="start"/>, which is only read. A goal conjunction
    /// counts as reached when its positive literals, and the positive literals of its FORALLs' bodies over their
    /// bounds, all hold in the closure. The budget counts the atoms added to the closure beyond the start state; when
    /// that count exceeds <see cref="ClassicalLimits.MaxReachabilityAtoms"/> the check stops at once with
    /// <see cref="Reachability.Unknown"/> and throws nothing. <paramref name="checkLimits"/> is called once per action
    /// in every layer that runs; whatever it throws propagates.
    /// </summary>
    public static Reachability Check(IReadOnlyList<Grounder.LiftedOperator> actions, StaticAnalysis statics,
        TheoremProver prover, MixedState start, IReadOnlyList<LiftedConjunction> goalDnf, ClassicalLimits limits,
        Action checkLimits, JoinStats? stats = null, bool indexedJoin = true)
    {
        var closure = new MixedState(start.Atoms());
        if (GoalHolds(goalDnf, prover, closure)) return Reachability.Reachable;

        stats ??= JoinStats.Of(start);
        var prepared = actions.Select(op => (Op: op, Conjunctions: op.Dnf.Select(c => Prepare(c, statics, stats, indexedJoin)).ToArray()))
            .ToArray();
        // The closure as an argument index (ADR-032), static facts apart: it grows with the closure, layer by layer.
        FactIndex? staticIndex = null, dynamicIndex = null;
        if (prepared.Any(a => a.Conjunctions.Any(c => c.Join is not null)))
        {
            staticIndex = new FactIndex();
            dynamicIndex = new FactIndex();
            foreach (var atom in start.Atoms()) Index(atom, statics, staticIndex, dynamicIndex);
        }
        var lookahead = new Lookahead(actions, goalDnf, statics, prover, start, stats);
        var pending = new HashSet<object>(LispEqualComparer.Instance);
        var newAtoms = new List<object>();
        HashSet<Symbol>? changed = null; // null: the first layer, which proves everything.
        int added = 0;

        while (true)
        {
            if (lookahead.ReachedNextLayer(closure)) return Reachability.Reachable;
            pending.Clear();
            newAtoms.Clear();
            foreach (var (op, conjunctions) in prepared)
            {
                checkLimits();
                foreach (var conjunction in conjunctions)
                {
                    if (changed is not null && !conjunction.AlwaysProve && !Touches(conjunction, changed)) continue;
                    var satisfiers = conjunction.Join is { } join
                        ? join.Satisfiers(staticIndex!, dynamicIndex!)
                        : Grounder.Satisfiers(prover, conjunction.Formula, closure);
                    foreach (var b in satisfiers)
                        foreach (var atom in OperatorApplication.ProcessEffectList(prover, closure, Unifier.Substitute(op.Add, b)))
                        {
                            if (atom is Cons { Car: var p } && ReferenceEquals(p, Protection)) continue;
                            if (closure.Contains(atom) || !pending.Add(atom)) continue;
                            if (!Unifier.IsGround(atom))
                                throw new ClassicalSolverException(
                                    $"the literal {SExprPrinter.Prin1(atom)} stays non-ground in the reachability check");
                            newAtoms.Add(atom);
                            if (added + newAtoms.Count > limits.MaxReachabilityAtoms) return Reachability.Unknown;
                        }
                }
            }
            if (newAtoms.Count == 0) return Reachability.Unreachable;

            changed = new HashSet<Symbol>();
            foreach (var atom in newAtoms)
            {
                closure.Add(atom);
                if (atom is Cons { Car: Symbol p }) changed.Add(p);
                if (dynamicIndex is not null) Index(atom, statics, staticIndex!, dynamicIndex);
            }
            added += newAtoms.Count;
            if (GoalHolds(goalDnf, prover, closure)) return Reachability.Reachable;
        }
    }

    /// <summary>
    /// The conjunction in <see cref="JoinOrder"/>: costed for the index and compiled for it when it can be
    /// (<see cref="IndexedJoin.TryCompile"/>), else costed for the prover's scan.
    /// </summary>
    static Conjunction Prepare(LiftedConjunction c, StaticAnalysis statics, JoinStats stats, bool indexedJoin)
    {
        var predicates = new List<Symbol>();
        bool always = false;
        foreach (var literal in c.Positive)
            if (literal is Cons { Car: Symbol p }) predicates.Add(p);
            else always = true;
        var join = indexedJoin ? IndexedJoin.TryCompile(JoinOrder.Order(c.Positive, statics, stats.Indexed()), statics) : null;
        var formula = join is null ? Formula(JoinOrder.Order(c.Positive, statics, stats)) : Symbol.Nil;
        return new Conjunction(join, formula, [.. predicates], always);
    }

    static void Index(object atom, StaticAnalysis statics, FactIndex staticIndex, FactIndex dynamicIndex)
    {
        if (FactIndex.Split(atom) is var (p, arguments))
            (statics.IsStatic(p) ? staticIndex : dynamicIndex).Add(p, arguments);
    }

    static bool Touches(Conjunction c, HashSet<Symbol> changed)
    {
        foreach (var p in c.Predicates)
            if (changed.Contains(p)) return true;
        return false;
    }

    static object Formula(IReadOnlyList<object> positives) =>
        positives.Count == 0 ? Symbol.Nil : Lisp.List([And, .. positives]);

    static bool GoalHolds(IReadOnlyList<LiftedConjunction> goalDnf, TheoremProver prover, MixedState closure)
    {
        foreach (var conjunction in goalDnf)
            if (Holds(conjunction, x => x, prover, closure)) return true;
        return false;
    }

    /// <summary>The conjunction's positive literals, then its FORALL bodies over their bounds, under <paramref name="substitute"/>.</summary>
    static bool Holds(LiftedConjunction c, Func<object, object> substitute, TheoremProver prover, MixedState closure)
    {
        var formula = substitute(Formula(c.Positive));
        if (c.Foralls.Count == 0)
            return Lisp.IsNil(formula) || prover.FindSatisfiers(formula, closure, Bindings.Empty, justOne: true).Count > 0;
        foreach (var b in Grounder.Satisfiers(prover, formula, closure))
        {
            Func<object, object> bound = x => Unifier.Substitute(substitute(x), b);
            if (c.Foralls.All(f => Grounder.Satisfiers(prover, bound(f.Bounds), closure)
                    .All(m => Holds(f.Body, x => Unifier.Substitute(bound(x), m), prover, closure))))
                return true;
        }
        return false;
    }

    /// <summary>
    /// Will the next layer reach the goal? A cheap, exact shortcut for goal conjunctions without FORALLs whose
    /// dynamic literals are ground, or become ground once their static literals are joined against the start state
    /// (in <c>(and (tube-in t1 ?s) (slot-of ?s rack8))</c>, one ground conjunction per slot of rack8). Each positive
    /// literal of such a ground conjunction is in the closure or added by some action whose positive literals, bound
    /// by unifying one of its plain add atoms with the literal, hold in the closure now. Static literals never change,
    /// so a binding of them that holds at the start holds in every layer. Saying yes lets the check stop before the
    /// layer's full join, usually the largest one; saying no proves nothing, and the layer runs as usual. A
    /// conjunction whose static join leaves a dynamic literal non-ground, or has more than
    /// <see cref="ClassicalLimits.MaxGoalConjunctions"/> bindings, gets no shortcut.
    /// </summary>
    sealed class Lookahead
    {
        readonly TheoremProver prover;
        readonly List<object[]> conjunctions = [];
        readonly Dictionary<object, object[]> achievers = new(LispEqualComparer.Instance);
        readonly HashSet<object> reached = new(LispEqualComparer.Instance);

        public Lookahead(IReadOnlyList<Grounder.LiftedOperator> actions, IReadOnlyList<LiftedConjunction> goalDnf,
            StaticAnalysis statics, TheoremProver prover, MixedState start, JoinStats stats)
        {
            this.prover = prover;
            foreach (var c in goalDnf)
            {
                if (c.Foralls.Count > 0) continue;
                if (c.Positive.All(Unifier.IsGround)) Add([.. c.Positive], actions);
                else
                    foreach (var ground in GroundDynamic(c, statics, start, stats))
                        Add(ground, actions);
            }
        }

        void Add(object[] conjunction, IReadOnlyList<Grounder.LiftedOperator> actions)
        {
            conjunctions.Add(conjunction);
            foreach (var goal in conjunction)
                if (!achievers.ContainsKey(goal)) achievers[goal] = Achievers(actions, goal);
        }

        /// <summary>
        /// The conjunction's dynamic literals under each satisfier of its static literals in <paramref name="start"/>;
        /// none when a dynamic literal stays non-ground or the bindings exceed the goal conjunction limit.
        /// </summary>
        IReadOnlyList<object[]> GroundDynamic(LiftedConjunction c, StaticAnalysis statics, MixedState start, JoinStats stats)
        {
            var dynamic = c.Positive.Where(l => l is Cons { Car: Symbol p } && !statics.IsStatic(p)).ToArray();
            var stat = c.Positive.Where(l => !dynamic.Contains(l)).ToArray();
            var result = new List<object[]>();
            foreach (var b in Grounder.Satisfiers(prover, Formula(JoinOrder.Order(stat, statics, stats)), start))
            {
                var ground = dynamic.Select(l => Unifier.Substitute(l, b)).ToArray();
                if (!ground.All(Unifier.IsGround) || result.Count == ClassicalLimits.MaxGoalConjunctions) return [];
                result.Add(ground);
            }
            return result;
        }

        /// <summary>The preconditions, bound to add <paramref name="goal"/>, of every action that can add it.</summary>
        static object[] Achievers(IReadOnlyList<Grounder.LiftedOperator> actions, object goal)
        {
            var result = new List<object>();
            foreach (var op in actions)
                foreach (var add in Lisp.Iterate(op.Add))
                {
                    if (add is not Cons { Car: Symbol { IsVariable: false } } || IsSpecial(add)) continue;
                    if (Unifier.Unify(add, goal) is not { } b) continue;
                    foreach (var c in op.Dnf) result.Add(Unifier.Substitute(Formula(c.Positive), b));
                }
            return [.. result];
        }

        static bool IsSpecial(object add) => add is Cons { Car: Symbol s }
            && (ReferenceEquals(s, Protection) || ReferenceEquals(s, Symbol.Intern("FORALL")));

        public bool ReachedNextLayer(MixedState closure)
        {
            foreach (var c in conjunctions)
                if (c.All(goal => closure.Contains(goal) || Achievable(goal, closure))) return true;
            return false;
        }

        bool Achievable(object goal, MixedState closure)
        {
            if (reached.Contains(goal)) return true;
            foreach (var formula in achievers[goal])
                if (Lisp.IsNil(formula) || prover.FindSatisfiers(formula, closure, Bindings.Empty, justOne: true).Count > 0)
                {
                    reached.Add(goal);
                    return true;
                }
            return false;
        }
    }
}
