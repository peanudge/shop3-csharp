using Shop3.Proving;
using Shop3.State;
using Shop3.Syntax;
using Shop3.Unification;

namespace Shop3.Hybrid.Classical;

/// <summary>
/// Which ground actions could help reach the goal from this state? Builds a small <see cref="Grounding"/> backward
/// from the goal (design spec 2026-12-11 §5.5, ADR-027): each subgoal atom is matched against the actions' add
/// effects, and each achiever's precondition is bound against the start state. A dynamic precondition atom the start
/// state cannot bind is left as a further subgoal; a static one must hold. The result only feeds
/// <see cref="RelaxedPlanHeuristic"/>, which orders the search and never prunes it, so the projection need not be
/// complete: an atom with no achiever in it gets a "leaf" action that adds it with no precondition, and an atom of the
/// start state that has achievers gets a fallback leaf, which h uses only when it would otherwise be null (ADR-035).
/// </summary>
internal static class GoalProjection
{
    static readonly Symbol Leaf = Symbol.Intern("LEAF"), Forall = Symbol.Intern("FORALL"),
        Protection = Symbol.Keyword("PROTECTION");

    const int LeafOrder = 999;

    /// <summary>
    /// One action conjunction: its positive literals, which <see cref="Builder"/>'s <c>Join</c> orders as it binds,
    /// and, of those, the dynamic ones.
    /// </summary>
    sealed record Conjunction(JoinOrder.JoinLiterals Literals, object[] DynamicPositives);

    /// <summary>An action with what the projection reads of it: its plain add atoms and its compiled conjunctions.</summary>
    sealed record Achiever(Grounder.LiftedOperator Op, Cons[] Adds, Conjunction[] Conjunctions);

    /// <summary>
    /// The goal projection of <paramref name="goal"/> from <paramref name="start"/>, which is only read. Throws
    /// <see cref="ClassicalSolverException"/> when the goal cannot be compiled or the projection has more than
    /// <see cref="ClassicalLimits.MaxProjectionActions"/> actions. <paramref name="checkLimits"/> is called once per
    /// subgoal.
    /// </summary>
    public static Grounding Build(IReadOnlyList<Grounder.LiftedOperator> actions, StaticAnalysis statics,
        TheoremProver prover, MixedState start, object goal, ClassicalLimits limits, Action checkLimits,
        JoinStats? stats = null) =>
        new Builder(actions, statics, prover, start, limits, checkLimits, stats ?? JoinStats.Of(start)).Run(goal);

    sealed class Builder
    {
        readonly Achiever[] achievers;
        readonly StaticAnalysis statics;
        readonly TheoremProver prover;
        readonly MixedState start;
        readonly ClassicalLimits limits;
        readonly Action checkLimits;
        readonly JoinStats stats;

        readonly AtomTable atoms = new();
        readonly List<GroundAction> result = [];
        readonly HashSet<object> seenHeads = new(LispEqualComparer.Instance);
        readonly HashSet<object> queued = new(LispEqualComparer.Instance);
        readonly Queue<object> queue = new();

        public Builder(IReadOnlyList<Grounder.LiftedOperator> actions, StaticAnalysis statics, TheoremProver prover,
            MixedState start, ClassicalLimits limits, Action checkLimits, JoinStats stats)
        {
            this.statics = statics;
            this.stats = stats;
            this.prover = prover;
            this.start = start;
            this.limits = limits;
            this.checkLimits = checkLimits;
            achievers = new Achiever[actions.Count];
            for (int i = 0; i < actions.Count; i++) achievers[i] = Compile(actions[i]);
        }

        Achiever Compile(Grounder.LiftedOperator op)
        {
            var adds = Lisp.Iterate(op.Add).Where(IsPlainAtom).Cast<Cons>().ToArray();
            var conjunctions = new Conjunction[op.Dnf.Count];
            for (int i = 0; i < conjunctions.Length; i++)
            {
                var dynamicPositives = op.Dnf[i].Positive.Where(IsDynamic).ToArray();
                conjunctions[i] = new Conjunction(Prepare(op.Dnf[i].Positive), dynamicPositives);
            }
            return new Achiever(op, adds, conjunctions);
        }

        JoinOrder.JoinLiterals Prepare(IReadOnlyList<object> positives) =>
            new(positives, statics, stats, boundDynamicFirst: true);

        public Grounding Run(object goal)
        {
            if (!FormulaCompiler.TryToDnf(goal, statics, out var dnf, out var tooLarge))
                throw new ClassicalSolverException(tooLarge
                    ? $"the goal has more than {ClassicalLimits.MaxGoalConjunctions} alternatives (ClassicalLimits)"
                    : "the goal cannot be grounded: it uses eval, call, a dynamic axiom or another form classical search does not "
                      + "support, or a negative literal whose variables no earlier positive atom binds");
            foreach (var conjunction in dnf) Seed(conjunction, Bindings.Empty);

            while (queue.Count > 0)
            {
                checkLimits();
                var target = queue.Dequeue();
                foreach (var achiever in achievers) Achieve(achiever, target);
            }

            var fallback = AddLeaves();

            var closure = new MixedState(start.Atoms());
            for (int id = 0; id < atoms.Count; id++)
            {
                var atom = atoms.Atom(id);
                if (!closure.Contains(atom)) closure.Add(atom);
            }
            return new Grounding(atoms, result, closure, fallback);
        }

        /// <summary>
        /// Starts subgoals from a goal conjunction's positive dynamic atoms (negative literals are ignored, as h_FF
        /// ignores them). Every ground goal atom gets an id, so <see cref="GoalTest"/> can name it; a false one is
        /// queued. A conjunction with variables is proved jointly against the start state, in <see cref="JoinOrder"/>,
        /// with the rule <see cref="Bind"/> uses: a dynamic literal no start answer carries to a complete binding is
        /// skipped, so static literals bind its variables (in <c>(and (tube-in t1 ?s) (slot-of ?s rack8))</c>, <c>?s</c>
        /// ranges over rack8's slots). The conjunction is already true when some complete binding makes every dynamic
        /// atom hold; otherwise each binding's dynamic atoms are seeded as for a ground goal. A dynamic atom that stays
        /// non-ground, or a conjunction whose static literals have no satisfier, is seeded literal by literal: a
        /// pattern no start fact satisfies is queued, and the start facts that do satisfy it get ids. A FORALL
        /// contributes its body once per satisfier of its static bounds.
        /// </summary>
        void Seed(LiftedConjunction conjunction, Bindings outer)
        {
            var dynamicPositives = conjunction.Positive.Where(IsDynamic).ToArray();
            if (conjunction.Positive.All(l => Unifier.IsGround(Unifier.Substitute(l, outer))))
                foreach (var literal in dynamicPositives) SeedLiteral(Unifier.Substitute(literal, outer));
            else
                SeedJointly(conjunction, dynamicPositives, outer);
            foreach (var forall in conjunction.Foralls)
                foreach (var m in Grounder.Satisfiers(prover, Unifier.Substitute(forall.Bounds, outer), start))
                    Seed(forall.Body, Compose(outer, m));
        }

        void SeedJointly(LiftedConjunction conjunction, object[] dynamicPositives, Bindings outer)
        {
            var complete = new List<object[]>();
            Join(Prepare(conjunction.Positive), outer,
                b => complete.Add([.. dynamicPositives.Select(l => Unifier.Substitute(l, b))]));
            if (complete.Count == 0)
            {
                foreach (var literal in dynamicPositives) SeedLiteral(Unifier.Substitute(literal, outer));
                return;
            }
            var holding = complete.FirstOrDefault(binding => binding.All(a => Unifier.IsGround(a) && start.Contains(a)));
            foreach (var binding in holding is null ? complete : [holding])
                foreach (var atom in binding) SeedLiteral(atom);
        }

        /// <summary>
        /// Seeds one dynamic atom: a ground one gets an id and is queued when false at the start; a non-ground one is
        /// queued as a pattern when no start fact satisfies it, and the start facts that do get ids.
        /// </summary>
        void SeedLiteral(object atom)
        {
            if (Unifier.IsGround(atom))
            {
                atoms.GetOrAdd(atom);
                if (!start.Contains(atom)) Enqueue(atom);
                return;
            }
            var holding = prover.FindSatisfiers(atom, start, Bindings.Empty, justOne: false);
            if (holding.Count == 0) Enqueue(atom);
            foreach (var b in holding)
            {
                var fact = Unifier.Substitute(atom, b);
                if (Unifier.IsGround(fact)) atoms.GetOrAdd(fact);
            }
        }

        void Enqueue(object atom)
        {
            if (queued.Add(atom)) queue.Enqueue(atom);
        }

        /// <summary>The achievers of <paramref name="target"/> from one action: one per add atom it unifies with.</summary>
        void Achieve(Achiever achiever, object target)
        {
            var targetCons = (Cons)target;
            foreach (var add in achiever.Adds)
            {
                if (!ReferenceEquals(add.Car, targetCons.Car)) continue;
                var unifier = Unifier.Unify(add, target);
                if (unifier is null) continue;
                // Keep only the action's variables bound to values: a variable of a pattern target binds nothing.
                var b = Bindings.Empty;
                foreach (var (v, value) in unifier.Pairs)
                    if (Unifier.IsGround(value) && !b.TryLookup(v, out _)) b = b.Bind(v, value);
                foreach (var conjunction in achiever.Conjunctions)
                    Bind(achiever, conjunction, b);
            }
        }

        /// <summary>
        /// Emits the achievers of one action conjunction for a target (ADR-037). When some complete binding makes every
        /// dynamic precondition hold at the start, only those bindings are emitted: the others would queue subgoals h_FF
        /// does not need (to put a held piece down, one free place is enough, and each occupied place would become a
        /// "clear this place" subgoal pulling in what sits there). Otherwise every binding is emitted. The rule is
        /// <see cref="SeedJointly"/>'s, applied to achievers. True when some complete binding was reached.
        /// </summary>
        bool Bind(Achiever achiever, Conjunction conjunction, Bindings b)
        {
            var complete = new List<Bindings>();
            bool any = Join(conjunction.Literals, b, complete.Add);
            var holding = complete.Where(HoldsAtStart).ToList();
            foreach (var c in holding.Count > 0 ? holding : complete) Emit(achiever, conjunction, c);
            return any;

            bool HoldsAtStart(Bindings c) => conjunction.DynamicPositives.All(l =>
            {
                var atom = Unifier.Substitute(l, c);
                return Unifier.IsGround(atom) && start.Contains(atom);
            });
        }

        /// <summary>
        /// Binds the literals from the start state, calling <paramref name="complete"/> for each complete binding. A
        /// dynamic literal that no start answer carries to a complete binding is skipped, to become a subgoal; a static
        /// literal must hold. True when some complete binding was reached.
        /// </summary>
        bool Join(JoinOrder.JoinLiterals literals, Bindings b, Action<Bindings> complete) =>
            Join(literals, new bool[literals.Atoms.Length], literals.Atoms.Length, b, complete);

        /// <summary>
        /// One step of the join: the next literal is chosen by <see cref="JoinOrder.JoinLiterals.Next"/> from the
        /// variables <paramref name="b"/> binds now (ADR-030). After a skipped
        /// dynamic literal its variables stay unbound, so the order of the rest is chosen again: a static relation
        /// that shares a bound variable is proved before a static literal whose variables are all unbound, which
        /// would list every object.
        /// </summary>
        bool Join(JoinOrder.JoinLiterals literals, bool[] done, int remaining, Bindings b, Action<Bindings> complete)
        {
            if (remaining == 0)
            {
                complete(b);
                return true;
            }
            int i = literals.Next(done, v => b.TryLookup(v, out _));
            done[i] = true;
            bool any = false;
            foreach (var answer in prover.FindSatisfiers(literals.Atoms[i], start, b, justOne: false))
                if (Join(literals, done, remaining - 1, Compose(b, answer), complete)) any = true;
            if (!any && literals.Dynamic[i]) any = Join(literals, done, remaining - 1, b, complete);
            done[i] = false;
            return any;
        }

        void Emit(Achiever achiever, Conjunction conjunction, Bindings b)
        {
            var head = Unifier.Substitute(achiever.Op.Head, b);
            if (!Unifier.IsGround(head) || seenHeads.Contains(head)) return;

            var pre = new object[conjunction.DynamicPositives.Length];
            for (int k = 0; k < pre.Length; k++)
            {
                pre[k] = Unifier.Substitute(conjunction.DynamicPositives[k], b);
                if (!Unifier.IsGround(pre[k])) return;
            }
            seenHeads.Add(head);

            var preIds = new SortedSet<int>();
            foreach (var atom in pre)
            {
                preIds.Add(atoms.GetOrAdd(atom));
                if (!start.Contains(atom)) Enqueue(atom);
            }
            var addIds = new SortedSet<int>();
            foreach (var add in achiever.Adds)
            {
                var atom = Unifier.Substitute(add, b);
                if (Unifier.IsGround(atom)) addIds.Add(atoms.GetOrAdd(atom));
            }
            Add(new GroundAction(head, achiever.Op.Order, [.. preIds], [], [], [.. addIds]));
        }

        /// <summary>
        /// A leaf action for every atom no projection action adds. Returns the fallback leaves (ADR-035): one for every
        /// atom of the start state that some projection action adds, which h adds only when it finds no relaxed plan
        /// without them. An atom true at the start is never queued, so its achievers are only those that happened to
        /// be bound for other subgoals; once a search state has lost it (an arm picked up a blocker), they may all
        /// need it back first, and h would be null.
        /// </summary>
        List<GroundAction> AddLeaves()
        {
            var achieved = new bool[atoms.Count];
            foreach (var a in result)
                foreach (var id in a.Add) achieved[id] = true;
            var fallback = new List<GroundAction>();
            for (int id = 0; id < achieved.Length; id++)
            {
                var leaf = new GroundAction(Lisp.List(Leaf, atoms.Atom(id)), LeafOrder, [], [], [], [id]);
                if (!achieved[id]) Add(leaf);
                else if (start.Contains(atoms.Atom(id))) fallback.Add(leaf);
            }
            return fallback;
        }

        void Add(GroundAction action)
        {
            result.Add(action);
            if (result.Count > limits.MaxProjectionActions)
                throw new ClassicalSolverException(
                    $"the goal projection has more than {limits.MaxProjectionActions} actions (ClassicalLimits)");
        }

        bool IsDynamic(object atom) => atom is Cons { Car: Symbol p } && !statics.IsStatic(p);
    }

    /// <summary>
    /// <paramref name="b"/> extended with an answer proved under it. The answers do not repeat <paramref name="b"/>
    /// (<see cref="TheoremProver.FindSatisfiers"/>); a variable an answer leaves unbound maps to itself and is skipped.
    /// </summary>
    static Bindings Compose(Bindings b, Bindings answer)
    {
        foreach (var (v, value) in answer.Pairs)
            if (!ReferenceEquals(v, value) && !b.TryLookup(v, out _)) b = b.Bind(v, value);
        return b;
    }

    static bool IsPlainAtom(object x) =>
        x is Cons { Car: Symbol { IsVariable: false } s } && !ReferenceEquals(s, Forall) && !ReferenceEquals(s, Protection)
        && !s.IsKeyword;
}
