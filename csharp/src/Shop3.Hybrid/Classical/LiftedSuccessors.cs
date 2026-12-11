using Shop3.Model;
using Shop3.Planning;
using Shop3.Proving;
using Shop3.State;
using Shop3.Syntax;
using Shop3.Unification;

namespace Shop3.Hybrid.Classical;

/// <summary>
/// Which actions apply in a search state, and where does each lead (spec 2026-12-11 lifted classical search §5.3)?
/// Each declared action's precondition is proved lifted against the state, conjunction by conjunction, its positive
/// atoms in <see cref="JoinOrder"/>: joined over an argument index of the facts (<see cref="IndexedJoin"/>, ADR-033),
/// the static facts indexed once and the node's dynamic facts per expansion, or by the prover when a conjunction has an
/// atom the index cannot answer (an axiom's). Each ground head is applied with the planner's own
/// <see cref="OperatorApplication.Apply"/>, so negatives, FORALLs and effects mean exactly what they mean to the planner,
/// and the change to the dynamic atoms is read off the action's expanded effect lists. Static atoms are collected once
/// from the start state; dynamic atoms get ids in <see cref="Atoms"/> as the search meets them.
/// </summary>
internal sealed class LiftedSuccessors
{
    static readonly Symbol And = Symbol.Intern("AND"), Protection = Symbol.Keyword("PROTECTION");

    /// <summary>
    /// An action, prepared once: its definition and its precondition conjunctions as join-ordered formulas. Every
    /// variable of an action's effects is a parameter (<c>PddlAction.CheckActionRules</c>), so the satisfier that
    /// grounds the head grounds the effects exactly as the planner's own first satisfier would.
    /// </summary>
    sealed record PreparedAction(Grounder.LiftedOperator Lifted, OperatorDef Def, Conjunction[] Conjunctions);

    /// <summary>One precondition conjunction: compiled for the index (<see cref="Join"/>), else a formula for the prover.</summary>
    sealed record Conjunction(IndexedJoin? Join, object Formula);

    readonly PreparedAction[] actions;
    readonly StaticAnalysis statics;
    readonly TheoremProver prover;
    readonly object[] staticAtoms;
    readonly FactIndex staticIndex = new();
    readonly bool anyIndexed;

    /// <summary>
    /// <paramref name="indexedJoin"/> false proves every conjunction with the prover, as before ADR-033 (tests compare
    /// the two).
    /// </summary>
    public LiftedSuccessors(Domain domain, IReadOnlyList<Grounder.LiftedOperator> actions, StaticAnalysis statics,
        TheoremProver prover, MixedState start, JoinStats? stats = null, bool indexedJoin = true)
    {
        this.statics = statics;
        this.prover = prover;
        var joinStats = stats ?? JoinStats.Of(start);

        this.actions = actions.Select(op => Prepare(op, domain.Operators[(Symbol)((Cons)op.Head).Car], joinStats, indexedJoin)).ToArray();
        anyIndexed = this.actions.Any(a => a.Conjunctions.Any(c => c.Join is not null));

        var staticList = new List<object>();
        var dynamicIds = new List<int>();
        foreach (var atom in start.Atoms())
        {
            if (IsDynamic(atom)) dynamicIds.Add(Atoms.GetOrAdd(atom));
            else
            {
                staticList.Add(atom);
                if (anyIndexed && FactIndex.Split(atom) is var (p, arguments)) staticIndex.Add(p, arguments);
            }
        }
        staticAtoms = [.. staticList];
        Start = SearchState.From(dynamicIds);
        shared = new MixedState(staticAtoms);
        sharedTag = shared.Tag();
    }

    // The working state Load reuses: the static atoms, built once; Load adds a node's dynamic atoms after sharedTag.
    readonly MixedState shared;
    readonly int sharedTag;

    /// <summary>
    /// The action's conjunctions in <see cref="JoinOrder"/>, chosen once from the start state's fact counts: costed for
    /// the index when the conjunction compiles for it, else for the prover's scan.
    /// </summary>
    PreparedAction Prepare(Grounder.LiftedOperator op, OperatorDef def, JoinStats stats, bool indexedJoin) =>
        new(op, def, op.Dnf.Select(c =>
        {
            var join = indexedJoin ? IndexedJoin.TryCompile(JoinOrder.Order(c.Positive, statics, stats.Indexed()), statics) : null;
            return new Conjunction(join, join is null ? Formula(JoinOrder.Order(c.Positive, statics, stats)) : Symbol.Nil);
        }).ToArray());

    // The dynamic atoms split into predicate and arguments, by id, as the index needs them; filled as ids appear.
    readonly List<(Symbol Predicate, object[] Arguments)?> split = [];

    /// <summary>An argument index of <paramref name="s"/>'s dynamic atoms, in id order.</summary>
    FactIndex DynamicIndex(SearchState s)
    {
        var index = new FactIndex();
        while (split.Count < Atoms.Count) split.Add(FactIndex.Split(Atoms.Atom(split.Count)));
        foreach (var id in s.Ids)
            if (split[id] is var (p, arguments)) index.Add(p, arguments);
        return index;
    }

    static object Formula(IReadOnlyList<object> positives) =>
        positives.Count == 0 ? Symbol.Nil : Lisp.List([And, .. positives]);

    /// <summary>The ids of the dynamic atoms the search has met.</summary>
    public AtomTable Atoms { get; } = new();

    public SearchState Start { get; }

    /// <summary>A new working state: the static atoms of the start state and the dynamic atoms of <paramref name="s"/>.</summary>
    public MixedState Materialize(SearchState s)
    {
        var ids = s.Ids;
        var atoms = new object[staticAtoms.Length + ids.Count];
        staticAtoms.CopyTo(atoms, 0);
        for (int i = 0; i < ids.Count; i++) atoms[staticAtoms.Length + i] = Atoms.Atom(ids[i]);
        return new MixedState(atoms);
    }

    /// <summary>
    /// The same working state as <see cref="Materialize"/>(s), without rebuilding the static atoms: one shared state
    /// holds them, and each call takes out the previous node's dynamic atoms and adds <paramref name="s"/>'s in id
    /// order. Every predicate is static or dynamic, so each predicate's atom list ends up in the order
    /// <see cref="Materialize"/> gives it, and so do the satisfiers <see cref="Expand"/> finds. Only the order of the
    /// predicates in <see cref="MixedState.Atoms"/> may differ. The result is valid until the next call; use
    /// <see cref="Materialize"/> to hold several working states at once.
    /// </summary>
    public MixedState Load(SearchState s)
    {
        shared.RetractTo(sharedTag);
        foreach (var id in s.Ids) shared.Add(Atoms.Atom(id));
        return shared;
    }

    /// <summary>
    /// The successors of <paramref name="s"/>: each applicable ground head once, in action definition order, then
    /// conjunction order, then satisfier order. <paramref name="working"/> is <see cref="Materialize"/>(s) or
    /// <see cref="Load"/>(s); every change made to it is undone before returning, so it holds the same atoms afterwards.
    /// A predicate's atom order may differ (undoing a delete puts the atom at the front, as after the planner's own
    /// backtracking), so every satisfier is found before the first action is applied, and <paramref name="working"/>
    /// must not be reused for another order-sensitive call: get each node's working state afresh.
    /// </summary>
    public IReadOnlyList<Successor> Expand(SearchState s, MixedState working)
    {
        var result = new List<Successor>();
        var seen = new HashSet<object>(LispEqualComparer.Instance);
        var presentDeletes = new List<object>();
        var absentAdds = new List<object>();
        var deleted = new List<int>();
        var added = new List<int>();
        // Candidate order is the node's: all satisfiers come from the state before any application reorders it.
        var candidates = new List<(PreparedAction Action, IReadOnlyList<Bindings> Satisfiers)>();
        var dynamicIndex = anyIndexed ? DynamicIndex(s) : null;
        foreach (var action in actions)
            foreach (var c in action.Conjunctions)
                candidates.Add((action, c.Join is { } join
                    ? join.Satisfiers(staticIndex, dynamicIndex!)
                    : Grounder.Satisfiers(prover, c.Formula, working)));
        foreach (var (action, satisfiers) in candidates)
            foreach (var b in satisfiers)
            {
                var head = Unifier.Substitute(action.Lifted.Head, b);
                if (!Unifier.IsGround(head))
                    throw new ClassicalSolverException(
                        $"the action head {SExprPrinter.Prin1(action.Lifted.Head)} stays non-ground: {SExprPrinter.Prin1(head)}");
                if (!seen.Add(head)) continue;
                var deletes = Unifier.Substitute(action.Lifted.Delete, b);
                var adds = Unifier.Substitute(action.Lifted.Add, b);

                // Which atoms can change: what Apply will delete that holds now, and add that does not.
                presentDeletes.Clear();
                absentAdds.Clear();
                foreach (var d in OperatorApplication.ProcessEffectList(prover, working, deletes))
                    if (IsDynamic(d) && working.Contains(d)) presentDeletes.Add(d);
                foreach (var a in OperatorApplication.ProcessEffectList(prover, working, adds))
                    if (IsDynamic(a) && !working.Contains(a)) absentAdds.Add(a);

                var tag = working.Tag();
                try
                {
                    if (OperatorApplication.Apply(prover, working, head, action.Def, null, ProtectionList.Empty) is null)
                        continue;
                    deleted.Clear();
                    added.Clear();
                    foreach (var d in presentDeletes)
                        if (!working.Contains(d) && Atoms.TryGet(d, out var id)) deleted.Add(id);
                    foreach (var a in absentAdds)
                        if (working.Contains(a)) added.Add(Atoms.GetOrAdd(a));
                }
                finally
                {
                    working.RetractTo(tag);
                }
                result.Add(new Successor(head, s.With(deleted, added), [.. added]));
            }
        return result;
    }

    /// <summary>Throws <see cref="ClassicalSolverException"/> when the search has met more dynamic atoms than allowed.</summary>
    public void CheckAtomLimit(ClassicalLimits limits)
    {
        if (Atoms.Count > limits.MaxDynamicAtoms)
            throw new ClassicalSolverException(
                $"the search has met more than {limits.MaxDynamicAtoms} dynamic atoms (ClassicalLimits)");
    }

    bool IsDynamic(object atom) =>
        atom is Cons { Car: Symbol p } && !ReferenceEquals(p, Protection) && !statics.IsStatic(p);
}

/// <summary>
/// One child of <see cref="LiftedSuccessors.Expand"/>: the ground action head, the state it leads to, and the ids of the
/// dynamic atoms it made true (false before, true after), in the order the action adds them.
/// </summary>
internal readonly record struct Successor(object Head, SearchState Next, IReadOnlyList<int> Added)
{
    public void Deconstruct(out object head, out SearchState next) => (head, next) = (Head, Next);
}
